//! Where the desktop app and its backend keep their files (REQ-017 AC4, ADR-0030).
//!
//! The state folder must be the one the backend resolves in `StateDirectory.Resolve`
//! (src/Factory.Web/Hosting/Desktop/StateDirectory.cs): the app finds `backend.json` there.

use std::path::PathBuf;

/// The platform the paths are for; a parameter so the rules are testable on any OS.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Platform {
    Windows,
    Linux,
    MacOs,
}

impl Platform {
    pub fn current() -> Self {
        if cfg!(windows) {
            Platform::Windows
        } else if cfg!(target_os = "macos") {
            Platform::MacOs
        } else {
            Platform::Linux
        }
    }
}

/// The folder of `backend.json`, `backend.lock`, `desktop.json` and `backend.log`:
/// `%LOCALAPPDATA%\SoftwareFactory`, `$XDG_STATE_HOME/software-factory` (or
/// `~/.local/state/software-factory`), or `~/Library/Application Support/SoftwareFactory`.
pub fn state_dir(platform: Platform, env: impl Fn(&str) -> Option<String>) -> Option<PathBuf> {
    match platform {
        Platform::Windows => env("LOCALAPPDATA").map(|d| PathBuf::from(d).join("SoftwareFactory")),
        Platform::Linux => xdg(&env, "XDG_STATE_HOME", &[".local", "state"]).map(|d| d.join("software-factory")),
        Platform::MacOs => home(&env).map(|h| h.join("Library").join("Application Support").join("SoftwareFactory")),
    }
}

/// The backend's data folder (database, secrets, runs, the team's `factory/` copy):
/// `%LOCALAPPDATA%\SoftwareFactory\data`, `$XDG_DATA_HOME/software-factory` (or
/// `~/.local/share/software-factory`), or the state folder's `data` on macOS.
pub fn data_dir(platform: Platform, env: impl Fn(&str) -> Option<String>) -> Option<PathBuf> {
    match platform {
        Platform::Linux => xdg(&env, "XDG_DATA_HOME", &[".local", "share"]).map(|d| d.join("software-factory")),
        _ => state_dir(platform, env).map(|d| d.join("data")),
    }
}

fn xdg(env: &impl Fn(&str) -> Option<String>, variable: &str, fallback: &[&str]) -> Option<PathBuf> {
    match env(variable).filter(|v| !v.is_empty()) {
        Some(dir) => Some(PathBuf::from(dir)),
        None => home(env).map(|h| fallback.iter().fold(h, |path, part| path.join(part))),
    }
}

fn home(env: &impl Fn(&str) -> Option<String>) -> Option<PathBuf> {
    env("HOME").filter(|h| !h.is_empty()).map(PathBuf::from)
}

/// A Windows path without the `\\?\` extended-length prefix that Tauri's resource folder carries
/// (`\\?\C:\…` becomes `C:\…`, `\\?\UNC\server\share` becomes `\\server\share`); any other path
/// stays as it is. ASP.NET's static files refuse a root with the prefix, so the backend answered the
/// UI's own scripts with 401 and the window stayed white (REQ-017 AC2).
pub fn without_verbatim_prefix(path: &str) -> String {
    match path.strip_prefix(r"\\?\") {
        Some(rest) if rest.len() >= 2 && rest.as_bytes()[1] == b':' => rest.to_string(),
        Some(rest) => match rest.strip_prefix(r"UNC\") {
            Some(share) => format!(r"\\{share}"),
            None => path.to_string(),
        },
        None => path.to_string(),
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    fn env<'a>(pairs: &'a [(&'a str, &'a str)]) -> impl Fn(&str) -> Option<String> + 'a {
        move |name| pairs.iter().find(|(k, _)| *k == name).map(|(_, v)| v.to_string())
    }

    #[test]
    fn state_dir_when_windows_should_be_under_local_app_data() {
        let dir = state_dir(Platform::Windows, env(&[("LOCALAPPDATA", r"C:\Users\ann\AppData\Local")]));
        assert_eq!(dir, Some(PathBuf::from(r"C:\Users\ann\AppData\Local").join("SoftwareFactory")));
    }

    #[test]
    fn state_dir_when_linux_without_xdg_should_be_under_local_state() {
        let dir = state_dir(Platform::Linux, env(&[("HOME", "/home/ann")]));
        assert_eq!(dir, Some(PathBuf::from("/home/ann/.local/state/software-factory")));
    }

    #[test]
    fn state_dir_when_linux_with_xdg_should_use_it() {
        let dir = state_dir(Platform::Linux, env(&[("HOME", "/home/ann"), ("XDG_STATE_HOME", "/tmp/state")]));
        assert_eq!(dir, Some(PathBuf::from("/tmp/state/software-factory")));
    }

    #[test]
    fn data_dir_when_linux_should_be_under_local_share() {
        let dir = data_dir(Platform::Linux, env(&[("HOME", "/home/ann"), ("XDG_DATA_HOME", "")]));
        assert_eq!(dir, Some(PathBuf::from("/home/ann/.local/share/software-factory")));
    }

    #[test]
    fn data_dir_when_windows_should_be_next_to_the_state() {
        let dir = data_dir(Platform::Windows, env(&[("LOCALAPPDATA", "L")]));
        assert_eq!(dir, Some(PathBuf::from("L").join("SoftwareFactory").join("data")));
    }

    #[test]
    fn state_dir_when_nothing_is_set_should_be_none() {
        assert_eq!(state_dir(Platform::Linux, env(&[])), None);
    }

    #[test]
    fn without_verbatim_prefix_when_a_drive_path_should_drop_the_prefix() {
        assert_eq!(
            without_verbatim_prefix(r"\\?\C:\Users\ann\AppData\Local\Software Factory"),
            r"C:\Users\ann\AppData\Local\Software Factory"
        );
    }

    #[test]
    fn without_verbatim_prefix_when_a_share_should_give_the_plain_share() {
        assert_eq!(without_verbatim_prefix(r"\\?\UNC\server\share\app"), r"\\server\share\app");
    }

    #[test]
    fn without_verbatim_prefix_when_no_prefix_should_keep_the_path() {
        assert_eq!(without_verbatim_prefix(r"C:\Program Files\App"), r"C:\Program Files\App");
        assert_eq!(without_verbatim_prefix("/usr/lib/software-factory"), "/usr/lib/software-factory");
        assert_eq!(without_verbatim_prefix(r"\\?\Volume{1234}\App"), r"\\?\Volume{1234}\App");
    }
}
