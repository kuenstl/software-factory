//! Links that leave the factory (REQ-002 AC28, ADR-0080): an issue in Jira or GitHub opens in the
//! system's browser, not in the factory's window, which would lose the UI and its token. Pages of
//! the factory itself (the local backend, the team server, the app's own pages) stay in the window.

use std::process::{Command, Stdio};
use tauri::Url;

/// Whether a navigation or a new-window request of the factory's window goes to another site: an
/// http(s) address that is neither a loopback or `localhost` address (the local backend, the app's
/// own pages) nor the team server's host.
pub fn opens_outside(url: &Url, server: Option<&Url>) -> bool {
    if url.scheme() != "http" && url.scheme() != "https" {
        return false;
    }
    let Some(host) = url.host_str() else {
        return false;
    };
    let host = host.trim_start_matches('[').trim_end_matches(']').to_ascii_lowercase();
    let local =
        host == "localhost" || host.ends_with(".localhost") || host.parse::<std::net::IpAddr>().map(|ip| ip.is_loopback()).unwrap_or(false);
    let server = server.is_some_and(|s| s.host_str().map(str::to_ascii_lowercase).as_deref() == Some(host.as_str()));
    !local && !server
}

/// Opens an http(s) address in the system's browser; anything else is ignored, so a page cannot
/// start a program through this.
pub fn open_in_browser(url: &Url) {
    if url.scheme() != "http" && url.scheme() != "https" {
        return;
    }
    #[cfg(target_os = "windows")]
    let mut command = Command::new("explorer");
    #[cfg(target_os = "macos")]
    let mut command = Command::new("open");
    #[cfg(not(any(target_os = "windows", target_os = "macos")))]
    let mut command = Command::new("xdg-open");
    command
        .arg(url.as_str())
        .stdin(Stdio::null())
        .stdout(Stdio::null())
        .stderr(Stdio::null());
    match command.spawn() {
        // Waited for on its own thread, so the opener leaves no zombie process behind.
        Ok(mut child) => {
            std::thread::spawn(move || child.wait());
        }
        Err(e) => eprintln!("The browser could not open {url}: {e}"),
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    fn url(text: &str) -> Url {
        Url::parse(text).unwrap()
    }

    #[test]
    fn opens_outside_should_be_true_for_a_jira_issue() {
        assert!(opens_outside(&url("https://jira.example.com/browse/ACME-16"), None));
    }

    #[test]
    fn opens_outside_should_be_true_for_a_github_issue() {
        assert!(opens_outside(&url("https://github.com/acme/thermostat/issues/16"), None));
    }

    #[test]
    fn opens_outside_should_be_false_for_the_local_backend() {
        assert!(!opens_outside(&url("http://127.0.0.1:40983/plan/ACME-16"), None));
        assert!(!opens_outside(&url("http://localhost:5114/"), None));
        assert!(!opens_outside(&url("http://[::1]:5114/"), None));
    }

    #[test]
    fn opens_outside_should_be_false_for_the_apps_own_pages() {
        assert!(!opens_outside(&url("http://tauri.localhost/index.html"), None));
        assert!(!opens_outside(&url("tauri://localhost/index.html"), None));
    }

    #[test]
    fn opens_outside_should_be_false_for_the_team_server() {
        let server = url("https://factory.example.com/");
        assert!(!opens_outside(&url("https://factory.example.com/plan/ACME-16"), Some(&server)));
        assert!(opens_outside(&url("https://jira.example.com/browse/ACME-16"), Some(&server)));
    }

    #[test]
    fn opens_outside_should_be_false_for_other_schemes() {
        assert!(!opens_outside(&url("mailto:someone@example.com"), None));
        assert!(!opens_outside(&url("file:///etc/passwd"), None));
    }
}
