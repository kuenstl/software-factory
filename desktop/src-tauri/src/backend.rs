//! Finding, starting and stopping the desktop backend (REQ-017 AC2, AC6, AC8; ADR-0020, ADR-0038).

use crate::http;
use serde::Deserialize;
use std::fs;
use std::path::{Path, PathBuf};
use std::process::{Command, Stdio};
use std::time::{Duration, Instant};

/// `backend.json` as `BackendFile.Write` writes it (camelCase JSON).
#[derive(Clone, Debug, Deserialize, PartialEq, Eq)]
#[serde(rename_all = "camelCase")]
pub struct BackendInfo {
    pub url: String,
    pub token: String,
    pub process_id: u32,
}

impl BackendInfo {
    /// The UI with this start's token in the fragment, which never reaches the server (ADR-0030).
    pub fn ui_url(&self) -> String {
        format!("{}/#token={}", self.url.trim_end_matches('/'), self.token)
    }
}

/// What the backend needs to start outside a checkout: its files from the app's resources and
/// the user's data folder.
#[derive(Clone, Debug)]
pub struct Layout {
    /// The backend executable, next to the app's own (Tauri's `externalBin`).
    pub executable: PathBuf,
    /// The app's `backend/` resources: `appsettings.json`, `wwwroot/ui`, `factory`, `demo-repo`.
    pub resources: PathBuf,
    pub state: PathBuf,
    pub data: PathBuf,
}

impl Layout {
    /// The command line: desktop hosting, the protected store, the data folder, and the
    /// team's `factory/` copy in it, so the user can edit it.
    pub fn arguments(&self) -> Vec<String> {
        let path = |p: &Path| p.to_string_lossy().into_owned();
        vec![
            format!("--contentRoot={}", path(&self.resources)),
            "--Factory:Hosting=Desktop".into(),
            "--Factory:Secrets=Protected".into(),
            format!("--Factory:StateDirectory={}", path(&self.state)),
            format!("--Factory:DataDirectory={}", path(&self.data)),
            format!("--Factory:ConfigDirectory={}", path(&self.data.join("factory"))),
            format!("--Factory:UiDirectory={}", path(&self.resources.join("wwwroot").join("ui"))),
            format!("--Factory:SourceRepository={}", path(&self.resources.join("demo-repo"))),
        ]
    }
}

pub const HEALTH_TIMEOUT: Duration = Duration::from_secs(2);

/// The running backend of this user, if `backend.json` names one that answers `/healthz`.
pub fn running(state: &Path) -> Option<BackendInfo> {
    let info = read_info(state)?;
    (http::request(&info.url, "GET", "/healthz", &[], HEALTH_TIMEOUT) == Some(200)).then_some(info)
}

pub fn read_info(state: &Path) -> Option<BackendInfo> {
    serde_json::from_str(&fs::read_to_string(state.join("backend.json")).ok()?).ok()
}

/// The running backend, or a new one started detached, so it outlives the window and the app (AC2).
/// A second start while one runs stops itself on the backend's lock (AC8).
pub fn ensure_running(layout: &Layout, timeout: Duration) -> Result<BackendInfo, String> {
    if let Some(info) = running(&layout.state) {
        return Ok(info);
    }

    copy_missing(&layout.resources.join("factory"), &layout.data.join("factory")).map_err(|e| format!("Could not copy factory/: {e}"))?;
    start_detached(layout)?;
    let deadline = Instant::now() + timeout;
    while Instant::now() < deadline {
        if let Some(info) = running(&layout.state) {
            return Ok(info);
        }
        std::thread::sleep(Duration::from_millis(250));
    }

    Err(format!(
        "The backend did not answer within {} s. Its log is {}.",
        timeout.as_secs(),
        layout.state.join("backend.log").display()
    ))
}

/// "Stop backend" (AC6): the backend stops as on Ctrl+C.
pub fn stop(info: &BackendInfo) -> bool {
    let bearer = format!("Bearer {}", info.token);
    let headers = [("Authorization", bearer.as_str()), ("X-Factory-Request", "1")];
    http::request(&info.url, "POST", "/api/backend/stop", &headers, HEALTH_TIMEOUT) == Some(202)
}

/// Stops the running backend, if any, and waits until it no longer answers, so the next start
/// reads the new settings (the first-run wizard, REQ-017 AC5). False when it still answers.
pub fn stop_and_wait(state: &Path, timeout: Duration) -> bool {
    let Some(info) = running(state) else { return true };
    stop(&info);
    let deadline = Instant::now() + timeout;
    while Instant::now() < deadline {
        if running(state).is_none() {
            return true;
        }
        std::thread::sleep(Duration::from_millis(250));
    }
    false
}

fn start_detached(layout: &Layout) -> Result<(), String> {
    fs::create_dir_all(&layout.state).map_err(|e| e.to_string())?;
    let log = fs::OpenOptions::new()
        .create(true)
        .append(true)
        .open(layout.state.join("backend.log"))
        .map_err(|e| format!("Could not open the backend log: {e}"))?;
    let mut command = Command::new(&layout.executable);
    command
        .args(layout.arguments())
        .current_dir(&layout.data)
        .stdin(Stdio::null())
        .stdout(log.try_clone().map_err(|e| e.to_string())?)
        .stderr(log);
    detach(&mut command);
    fs::create_dir_all(&layout.data).map_err(|e| e.to_string())?;
    let mut child = command
        .spawn()
        .map_err(|e| format!("Could not start {}: {e}", layout.executable.display()))?;
    // Reaped when it ends while the app runs; otherwise it lives on without the app.
    std::thread::spawn(move || child.wait());
    Ok(())
}

#[cfg(unix)]
fn detach(command: &mut Command) {
    use std::os::unix::process::CommandExt;
    // Its own process group: a signal to the app's group (e.g. Ctrl+C in a terminal) leaves it running.
    command.process_group(0);
}

#[cfg(windows)]
fn detach(command: &mut Command) {
    use std::os::windows::process::CommandExt;
    const CREATE_NEW_PROCESS_GROUP: u32 = 0x0000_0200;
    const CREATE_NO_WINDOW: u32 = 0x0800_0000;
    command.creation_flags(CREATE_NEW_PROCESS_GROUP | CREATE_NO_WINDOW);
}

/// Copies the files of `from` that `to` lacks: the user's copy of `factory/` is never overwritten,
/// but a file a newer release added (such as `refinement/steps.md`) reaches an existing copy.
pub fn copy_missing(from: &Path, to: &Path) -> std::io::Result<()> {
    if !from.exists() {
        return Ok(());
    }
    if to.exists() {
        return copy_tree(from, to);
    }
    let staging = to.with_extension("copying");
    let _ = fs::remove_dir_all(&staging);
    copy_tree(from, &staging)?;
    fs::rename(&staging, to)
}

fn copy_tree(from: &Path, to: &Path) -> std::io::Result<()> {
    fs::create_dir_all(to)?;
    for entry in fs::read_dir(from)? {
        let entry = entry?;
        let target = to.join(entry.file_name());
        if entry.file_type()?.is_dir() {
            copy_tree(&entry.path(), &target)?;
        } else if !target.exists() {
            fs::copy(entry.path(), target)?;
        }
    }
    Ok(())
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn read_info_when_the_backend_wrote_its_file_should_parse_it() {
        let state = tempfile::tempdir().unwrap();
        fs::write(
            state.path().join("backend.json"),
            r#"{ "url": "http://127.0.0.1:52114", "token": "abc_-1", "processId": 4242 }"#,
        )
        .unwrap();

        let info = read_info(state.path()).unwrap();

        assert_eq!(
            info,
            BackendInfo {
                url: "http://127.0.0.1:52114".into(),
                token: "abc_-1".into(),
                process_id: 4242
            }
        );
        assert_eq!(info.ui_url(), "http://127.0.0.1:52114/#token=abc_-1");
    }

    #[test]
    fn running_when_the_named_backend_does_not_answer_should_be_none() {
        let state = tempfile::tempdir().unwrap();
        let port = std::net::TcpListener::bind("127.0.0.1:0").unwrap().local_addr().unwrap().port();
        fs::write(
            state.path().join("backend.json"),
            format!(r#"{{ "url": "http://127.0.0.1:{port}", "token": "t", "processId": 1 }}"#),
        )
        .unwrap();

        assert_eq!(running(state.path()), None);
    }

    #[test]
    fn arguments_when_built_should_name_desktop_hosting_and_the_folders() {
        let layout = Layout {
            executable: "/opt/sf/factory-backend".into(),
            resources: "/opt/sf/backend".into(),
            state: "/home/ann/.local/state/software-factory".into(),
            data: "/home/ann/.local/share/software-factory".into(),
        };

        let arguments = layout.arguments();

        assert!(arguments.contains(&"--Factory:Hosting=Desktop".to_string()));
        assert!(arguments.contains(&"--Factory:Secrets=Protected".to_string()));
        assert!(arguments.contains(&format!(
            "--Factory:ConfigDirectory={}",
            Path::new("/home/ann/.local/share/software-factory").join("factory").display()
        )));
        assert!(arguments.iter().any(|a| a.starts_with("--contentRoot=")));
    }

    #[test]
    fn copy_missing_when_the_target_is_absent_should_copy_the_tree_and_never_overwrite() {
        let from = tempfile::tempdir().unwrap();
        fs::create_dir_all(from.path().join("prompts")).unwrap();
        fs::write(from.path().join("prompts").join("run.md"), "v1").unwrap();
        let data = tempfile::tempdir().unwrap();
        let to = data.path().join("factory");

        copy_missing(from.path(), &to).unwrap();
        fs::write(to.join("prompts").join("run.md"), "edited").unwrap();
        copy_missing(from.path(), &to).unwrap();

        assert_eq!(fs::read_to_string(to.join("prompts").join("run.md")).unwrap(), "edited");
    }

    #[test]
    fn copy_missing_when_a_release_added_a_file_should_add_it_and_keep_the_edited_ones() {
        let from = tempfile::tempdir().unwrap();
        fs::create_dir_all(from.path().join("refinement")).unwrap();
        fs::write(from.path().join("refinement").join("system.md"), "v2").unwrap();
        fs::write(from.path().join("refinement").join("steps.md"), "new").unwrap();
        let data = tempfile::tempdir().unwrap();
        let to = data.path().join("factory");
        fs::create_dir_all(to.join("refinement")).unwrap();
        fs::write(to.join("refinement").join("system.md"), "edited").unwrap();

        copy_missing(from.path(), &to).unwrap();

        assert_eq!(fs::read_to_string(to.join("refinement").join("steps.md")).unwrap(), "new");
        assert_eq!(fs::read_to_string(to.join("refinement").join("system.md")).unwrap(), "edited");
    }
}
