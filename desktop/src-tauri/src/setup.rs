//! The first-run wizard (REQ-017 AC5, ADR-0054): the app's own page `setup.html` asks for the mode,
//! the systems and the tokens, and these functions hand them to the backend executable's `setup` and
//! `secrets` commands. Settings and tokens go in on standard input, never as arguments, so they never
//! show in the process list; the wizard keeps no copy of a token.

use crate::backend::Layout;
use serde_json::Value;
use std::io::Write;
use std::path::Path;
use std::process::{Command, Stdio};

/// Whether "Open" and the app's start show the wizard: only on a first install, before the wizard was
/// finished and before any backend made the data folder's `factory/` copy. An install from before the
/// wizard opens the factory as it did; its wizard is in the tray's "Set up…".
pub fn shows_on_open(setup_done: bool, data: &Path) -> bool {
    !setup_done && !data.join("factory").exists()
}

/// The address the factory's window navigates to for "Switch to real mode" (REQ-017 AC5.6,
/// ADR-0057). The app catches the navigation, cancels it and opens the wizard; the UI has no
/// route there.
pub const SETUP_PATH: &str = "/desktop/setup";

/// `window.factoryDesktop.openSetup`, which the app gives the factory's window of a local backend
/// (`frame::window_script`) and the UI's "Switch to real mode" calls. It grants the backend's UI
/// nothing else; the wizard's commands stay out of its reach (ADR-0054).
pub const OPEN_SETUP: &str = "() => window.location.assign('/desktop/setup')";

/// Whether a navigation of the factory's window asks for the wizard: the path of [`SETUP_PATH`]
/// on the backend's http address.
pub fn asks_for_setup(scheme: &str, path: &str) -> bool {
    (scheme == "http" || scheme == "https") && path == SETUP_PATH
}

/// The output of `git --version`, or None when git cannot be run (the factory needs it, REQ-017 AC5).
pub fn git_version() -> Option<String> {
    let mut command = Command::new("git");
    command.arg("--version");
    hide_window(&mut command);
    let output = command.output().ok()?;
    output
        .status
        .success()
        .then(|| String::from_utf8_lossy(&output.stdout).trim().to_string())
}

/// The backend executable with a command's words first, then the app's usual arguments, so the
/// command sees the same data folder and settings file as the backend it starts.
pub fn sidecar_command(layout: &Layout, words: &[&str]) -> Command {
    let mut command = Command::new(&layout.executable);
    command.args(words).args(layout.arguments()).current_dir(&layout.data);
    hide_window(&mut command);
    command
}

/// Runs a command of the backend executable with `input` on standard input; its standard output on
/// success, else the error it wrote.
pub fn run(layout: &Layout, words: &[&str], input: &str) -> Result<String, String> {
    std::fs::create_dir_all(&layout.data).map_err(|e| e.to_string())?;
    let mut child = sidecar_command(layout, words)
        .stdin(Stdio::piped())
        .stdout(Stdio::piped())
        .stderr(Stdio::piped())
        .spawn()
        .map_err(|e| format!("Could not start {}: {e}", layout.executable.display()))?;
    // A backend that refuses early may exit before reading its input: its exit status and
    // standard error say why, not the broken pipe of the write.
    let written = match child.stdin.take() {
        Some(mut stdin) => stdin.write_all(input.as_bytes()),
        None => Ok(()),
    };
    let output = child.wait_with_output().map_err(|e| e.to_string())?;
    if output.status.success() {
        written.map_err(|e| e.to_string())?;
    }
    if output.status.success() {
        Ok(String::from_utf8_lossy(&output.stdout).into_owned())
    } else {
        let error = String::from_utf8_lossy(&output.stderr).trim().to_string();
        Err(if error.is_empty() {
            format!("{} failed ({})", words.join(" "), output.status)
        } else {
            error
        })
    }
}

/// `setup check`: what real mode still needs on this machine, as JSON.
pub fn check(layout: &Layout) -> Result<Value, String> {
    check_with(layout, &["setup", "check"])
}

/// `setup check --without-agents`: the same without starting the Copilot and Claude CLIs, which
/// can take seconds each (REQ-017 AC5.2).
pub fn check_without_agents(layout: &Layout) -> Result<Value, String> {
    check_with(layout, &["setup", "check", "--without-agents"])
}

fn check_with(layout: &Layout, words: &[&str]) -> Result<Value, String> {
    let output = run(layout, words, "")?;
    serde_json::from_str(&output).map_err(|e| format!("setup check: {e}"))
}

/// `setup save`: the wizard's settings (never a token; the backend refuses unknown fields).
pub fn save(layout: &Layout, settings: &Value) -> Result<(), String> {
    run(layout, &["setup", "save"], &settings.to_string()).map(|_| ())
}

/// `setup reach`: whether git finds a repository at the address (REQ-017 AC5.2, ADR-nqp9), as
/// `{ answer, detail, cloneUrl }`. The address goes in on standard input, as one line.
pub fn reach(layout: &Layout, address: &str) -> Result<Value, String> {
    let address = address.trim();
    if address.contains(['\n', '\r']) {
        return Err("The repository address must be one line.".into());
    }
    let output = run(layout, &["setup", "reach"], &format!("{address}\n"))?;
    serde_json::from_str(&output).map_err(|e| format!("setup reach: {e}"))
}

/// `secrets set <name>` with the value on standard input. Only a secret the check asks for is
/// accepted, and only a one-line value, as `secrets set` reads the first line.
pub fn store_secret(layout: &Layout, report: &Value, name: &str, value: &str) -> Result<(), String> {
    if !asks_for(report, name) {
        return Err(format!("'{name}' is not a token this setup needs."));
    }
    let value = value.trim();
    if value.is_empty() || value.contains(['\n', '\r']) {
        return Err(format!("The value for '{name}' must be one line."));
    }
    run(layout, &["secrets", "set", name], &format!("{value}\n")).map(|_| ())
}

/// Whether `setup check`'s report names the secret.
pub fn asks_for(report: &Value, name: &str) -> bool {
    report["secrets"]
        .as_array()
        .is_some_and(|tokens| tokens.iter().any(|s| s["name"].as_str() == Some(name)))
}

/// The name of the token `setup check`'s report asks for a system ("Jira", "TeamCity"), so the
/// wizard can ask for it beside the system's address before it knows the name the settings give it.
pub fn token_of(report: &Value, system: &str) -> Option<String> {
    report["secrets"]
        .as_array()?
        .iter()
        .find(|s| s["for"].as_str() == Some(system))
        .and_then(|s| s["name"].as_str())
        .map(str::to_string)
}

#[cfg(windows)]
fn hide_window(command: &mut Command) {
    use std::os::windows::process::CommandExt;
    const CREATE_NO_WINDOW: u32 = 0x0800_0000;
    command.creation_flags(CREATE_NO_WINDOW);
}

#[cfg(not(windows))]
fn hide_window(_command: &mut Command) {}

#[cfg(test)]
mod tests {
    use super::*;
    use serde_json::json;
    use std::path::PathBuf;
    #[cfg(unix)]
    use std::sync::Mutex;

    // The tests that write a stand-in backend and run it take turns: a fork in another test while
    // the script is still open for writing makes its exec fail with "Text file busy" (ETXTBSY).
    #[cfg(unix)]
    static STAND_IN_BACKENDS: Mutex<()> = Mutex::new(());

    fn layout(executable: PathBuf, data: PathBuf) -> Layout {
        Layout {
            executable,
            resources: "/opt/sf/backend".into(),
            state: data.join("state"),
            data,
        }
    }

    #[test]
    fn asks_for_setup_when_the_window_goes_to_the_setup_path_should_be_true_and_otherwise_false() {
        assert!(asks_for_setup("http", "/desktop/setup"));
        assert!(asks_for_setup("https", "/desktop/setup"));
        assert!(!asks_for_setup("http", "/"));
        assert!(!asks_for_setup("http", "/desktop/setup/more"));
        assert!(!asks_for_setup("tauri", "/desktop/setup"));
    }

    #[test]
    fn open_setup_should_navigate_to_the_setup_path() {
        assert_eq!(OPEN_SETUP, format!("() => window.location.assign('{SETUP_PATH}')"));
    }

    #[test]
    fn shows_on_open_when_first_installed_should_be_true_and_otherwise_false() {
        let data = tempfile::tempdir().unwrap();

        assert!(shows_on_open(false, data.path()));
        assert!(!shows_on_open(true, data.path()));

        // A backend from before the wizard copied factory/ into the data folder.
        std::fs::create_dir_all(data.path().join("factory")).unwrap();
        assert!(!shows_on_open(false, data.path()));
    }

    #[test]
    fn sidecar_command_when_built_should_put_the_words_first_and_the_app_arguments_after() {
        let layout = layout("/opt/sf/factory-backend".into(), "/home/ann/.local/share/software-factory".into());

        let command = sidecar_command(&layout, &["secrets", "set", "jira-token"]);
        let args: Vec<String> = command.get_args().map(|a| a.to_string_lossy().into_owned()).collect();

        assert_eq!(&args[..3], ["secrets", "set", "jira-token"]);
        assert!(args.contains(&"--Factory:Secrets=Protected".to_string()));
        assert_eq!(args.len(), 3 + layout.arguments().len());
    }

    #[test]
    fn asks_for_when_the_report_names_the_secret_should_be_true_and_otherwise_false() {
        let report = json!({ "secrets": [{ "name": "jira-token", "stored": false }] });

        assert!(asks_for(&report, "jira-token"));
        assert!(!asks_for(&report, "ssh-key"));
        assert!(!asks_for(&json!({}), "jira-token"));
    }

    #[test]
    fn token_of_when_the_report_has_the_system_should_name_its_token_and_otherwise_none() {
        let report = json!({ "secrets": [
            { "name": "jira-token", "for": "Jira" },
            { "name": "ci-token", "for": "TeamCity" },
            { "name": "github-token", "for": "GitHub (repository)" }
        ] });

        assert_eq!(token_of(&report, "Jira").as_deref(), Some("jira-token"));
        assert_eq!(token_of(&report, "TeamCity").as_deref(), Some("ci-token"));
        assert_eq!(token_of(&report, "GitHub"), None);
        assert_eq!(token_of(&json!({}), "Jira"), None);
    }

    #[test]
    fn store_secret_when_the_name_is_not_asked_for_should_refuse_without_running_anything() {
        let data = tempfile::tempdir().unwrap();
        let layout = layout("/nonexistent/factory-backend".into(), data.path().into());

        let error = store_secret(&layout, &json!({ "secrets": [] }), "jira-token", "t").unwrap_err();

        assert!(error.contains("not a token this setup needs"));
    }

    #[test]
    fn store_secret_when_the_value_has_two_lines_should_refuse() {
        let data = tempfile::tempdir().unwrap();
        let layout = layout("/nonexistent/factory-backend".into(), data.path().into());
        let report = json!({ "secrets": [{ "name": "jira-token" }] });

        assert!(store_secret(&layout, &report, "jira-token", "a\nb")
            .unwrap_err()
            .contains("one line"));
        assert!(store_secret(&layout, &report, "jira-token", "  ").unwrap_err().contains("one line"));
    }

    #[cfg(unix)]
    #[test]
    fn run_when_the_command_reads_standard_input_should_get_the_value_and_never_an_argument() {
        // A stand-in backend that writes its arguments and its input where the test can read them.
        let _turn = STAND_IN_BACKENDS.lock().unwrap_or_else(|e| e.into_inner());
        let data = tempfile::tempdir().unwrap();
        let script = data.path().join("backend.sh");
        std::fs::write(&script, "#!/bin/sh\necho \"$@\" > args.txt\ncat > input.txt\necho ok\n").unwrap();
        use std::os::unix::fs::PermissionsExt;
        std::fs::set_permissions(&script, std::fs::Permissions::from_mode(0o700)).unwrap();
        let layout = layout(script, data.path().into());
        let report = json!({ "secrets": [{ "name": "jira-token" }] });

        store_secret(&layout, &report, "jira-token", " s3cr3t ").unwrap();

        assert_eq!(std::fs::read_to_string(data.path().join("input.txt")).unwrap(), "s3cr3t\n");
        let args = std::fs::read_to_string(data.path().join("args.txt")).unwrap();
        assert!(args.starts_with("secrets set jira-token "));
        assert!(!args.contains("s3cr3t"));
    }

    #[cfg(unix)]
    #[test]
    fn check_without_agents_should_ask_the_backend_not_to_start_the_agent_tools() {
        let _turn = STAND_IN_BACKENDS.lock().unwrap_or_else(|e| e.into_inner());
        let data = tempfile::tempdir().unwrap();
        let script = data.path().join("backend.sh");
        std::fs::write(&script, "#!/bin/sh\necho \"$@\" > args.txt\necho '{ \"ready\": false }'\n").unwrap();
        use std::os::unix::fs::PermissionsExt;
        std::fs::set_permissions(&script, std::fs::Permissions::from_mode(0o700)).unwrap();
        let layout = layout(script, data.path().into());

        let report = check_without_agents(&layout).unwrap();

        assert_eq!(report["ready"], false);
        let args = std::fs::read_to_string(data.path().join("args.txt")).unwrap();
        assert!(args.starts_with("setup check --without-agents "), "{args}");
    }

    #[cfg(unix)]
    #[test]
    fn reach_when_asked_should_send_the_address_on_standard_input_and_read_the_answer() {
        let _turn = STAND_IN_BACKENDS.lock().unwrap_or_else(|e| e.into_inner());
        let data = tempfile::tempdir().unwrap();
        let script = data.path().join("backend.sh");
        std::fs::write(
            &script,
            "#!/bin/sh\necho \"$@\" > args.txt\ncat > input.txt\necho '{ \"answer\": \"missing\", \"detail\": \"not found, or private\" }'\n",
        )
        .unwrap();
        use std::os::unix::fs::PermissionsExt;
        std::fs::set_permissions(&script, std::fs::Permissions::from_mode(0o700)).unwrap();
        let layout = layout(script, data.path().into());

        let answer = reach(&layout, " https://github.com/kuenstl/thermostat-dem ").unwrap();

        assert_eq!(answer["answer"], "missing");
        assert_eq!(
            std::fs::read_to_string(data.path().join("input.txt")).unwrap(),
            "https://github.com/kuenstl/thermostat-dem\n"
        );
        assert!(std::fs::read_to_string(data.path().join("args.txt"))
            .unwrap()
            .starts_with("setup reach "));
    }

    #[test]
    fn reach_when_the_address_has_two_lines_should_refuse_without_running_anything() {
        let data = tempfile::tempdir().unwrap();
        let layout = layout("/nonexistent/factory-backend".into(), data.path().into());

        assert!(reach(&layout, "https://github.com/a/b\nmore").unwrap_err().contains("one line"));
    }

    #[cfg(unix)]
    #[test]
    fn run_when_the_command_fails_should_return_what_it_wrote_on_standard_error() {
        let _turn = STAND_IN_BACKENDS.lock().unwrap_or_else(|e| e.into_inner());
        let data = tempfile::tempdir().unwrap();
        let script = data.path().join("backend.sh");
        std::fs::write(
            &script,
            "#!/bin/sh\necho 'jiraBaseUrl must be an absolute https:// URL' >&2\nexit 1\n",
        )
        .unwrap();
        use std::os::unix::fs::PermissionsExt;
        std::fs::set_permissions(&script, std::fs::Permissions::from_mode(0o700)).unwrap();
        let layout = layout(script, data.path().into());

        let error = save(&layout, &json!({ "jiraBaseUrl": "http://jira" })).unwrap_err();

        assert_eq!(error, "jiraBaseUrl must be an absolute https:// URL");
    }
}
