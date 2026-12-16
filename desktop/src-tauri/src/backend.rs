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

/// How long a backend that was killed may take to go.
pub const KILL_TIMEOUT: Duration = Duration::from_secs(10);

/// The backend executable's name, as the system lists its process.
const PROCESS_NAME: &str = "factory-backend";

/// Stops the running backend, if any, and waits until it no longer answers and its process has
/// ended, so the next start reads the new settings (the first-run wizard, REQ-017 AC5) and an update
/// can replace its files (AC13). A backend stops answering at once but may take a while longer to
/// end (its hosted services finish, and it still holds its executable and `backend.lock`); one
/// still there after `timeout` is killed. False when it is still there after that. Blocks: call it
/// off the async runtime.
pub fn stop_and_wait(state: &Path, timeout: Duration) -> bool {
    let Some(info) = running(state) else { return true };
    stop(&info);
    let pid = info.process_id;
    let gone = || running(state).is_none() && !process_runs(pid);
    if wait_until(gone, timeout) {
        return true;
    }
    kill(pid);
    wait_until(gone, KILL_TIMEOUT)
}

fn wait_until(done: impl Fn() -> bool, timeout: Duration) -> bool {
    let deadline = Instant::now() + timeout;
    loop {
        if done() {
            return true;
        }
        if Instant::now() >= deadline {
            return false;
        }
        std::thread::sleep(Duration::from_millis(250));
    }
}

/// Whether the backend's process `pid` still runs: a process of that number with the backend's
/// name, so a number the system gave to another process since is not taken for it. False when the
/// system cannot be asked.
pub fn process_runs(pid: u32) -> bool {
    process_listed(pid, PROCESS_NAME)
}

#[cfg(windows)]
fn process_listed(pid: u32, name: &str) -> bool {
    let mut command = Command::new("tasklist");
    command.args([
        "/FI",
        &format!("PID eq {pid}"),
        "/FI",
        &format!("IMAGENAME eq {name}.exe"),
        "/NH",
        "/FO",
        "CSV",
    ]);
    hide_console(&mut command);
    command
        .output()
        .is_ok_and(|out| tasklist_lists(&String::from_utf8_lossy(&out.stdout), pid))
}

#[cfg(not(windows))]
fn process_listed(pid: u32, name: &str) -> bool {
    Command::new("ps")
        .args(["-o", "stat=", "-o", "comm=", "-p", &pid.to_string()])
        .stderr(Stdio::null())
        .output()
        .is_ok_and(|out| ps_lists(&String::from_utf8_lossy(&out.stdout), name))
}

/// Whether `tasklist /FO CSV /NH` names the process `pid` (`"factory-backend.exe","4242",…`); with no
/// match it prints a note instead, in the system's language.
pub fn tasklist_lists(output: &str, pid: u32) -> bool {
    let quoted = format!("\"{pid}\"");
    output.lines().any(|line| line.split(',').nth(1) == Some(quoted.as_str()))
}

/// Whether `ps -o stat= -o comm=` names a running process of that name: not a zombie (`Z`), which
/// has ended and only waits to be reaped. `comm` is the name (Linux, at most 15 characters) or the
/// path (macOS).
pub fn ps_lists(output: &str, name: &str) -> bool {
    output.lines().any(|line| {
        let Some((stat, command)) = line.trim().split_once(char::is_whitespace) else {
            return false;
        };
        !stat.starts_with('Z') && Path::new(command.trim()).file_name().is_some_and(|n| n == name)
    })
}

/// Ends the process `pid` at once, as a last resort for a backend that does not stop.
fn kill(pid: u32) {
    #[cfg(windows)]
    let mut command = {
        let mut command = Command::new("taskkill");
        command.args(["/PID", &pid.to_string(), "/T", "/F"]);
        hide_console(&mut command);
        command
    };
    #[cfg(not(windows))]
    let mut command = {
        let mut command = Command::new("kill");
        command.args(["-KILL", &pid.to_string()]);
        command
    };
    let _ = command.stdout(Stdio::null()).stderr(Stdio::null()).status();
}

#[cfg(windows)]
fn hide_console(command: &mut Command) {
    use std::os::windows::process::CommandExt;
    const CREATE_NO_WINDOW: u32 = 0x0800_0000;
    command.creation_flags(CREATE_NO_WINDOW);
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

    #[test]
    fn tasklist_lists_when_the_process_is_listed_should_be_true() {
        let output = "\"factory-backend.exe\",\"4242\",\"Console\",\"1\",\"120.000 K\"\r\n";
        assert!(tasklist_lists(output, 4242));
        assert!(!tasklist_lists(output, 424));
        assert!(!tasklist_lists(
            "INFO: No tasks are running which match the specified criteria.\r\n",
            4242
        ));
    }

    #[test]
    fn ps_lists_should_match_the_name_and_skip_an_ended_process() {
        assert!(ps_lists("Ssl  factory-backend\n", "factory-backend"));
        assert!(ps_lists(
            "S    /Applications/Software Factory.app/Contents/MacOS/factory-backend\n",
            "factory-backend"
        ));
        assert!(!ps_lists("Z    factory-backend\n", "factory-backend"));
        assert!(!ps_lists("S    bash\n", "factory-backend"));
        assert!(!ps_lists("", "factory-backend"));
    }

    #[cfg(unix)]
    #[test]
    fn process_listed_should_follow_a_process_until_it_ends() {
        let mut child = Command::new("sleep").arg("30").spawn().unwrap();
        let pid = child.id();

        assert!(process_listed(pid, "sleep"));
        assert!(!process_listed(pid, "factory-backend"));
        kill(pid);
        child.wait().unwrap();
        assert!(!process_listed(pid, "sleep"));
    }

    #[test]
    fn stop_and_wait_when_no_backend_answers_should_be_true_at_once() {
        let state = tempfile::tempdir().unwrap();

        assert!(stop_and_wait(state.path(), Duration::from_secs(5)));
    }
}
