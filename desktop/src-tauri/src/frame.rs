//! The factory's window has no system title bar; the UI draws a slim one with "Minimize",
//! "Maximize" and "Close" (REQ-017 AC10, ADR-0069). The app gives the window
//! `window.factoryDesktop.window` for the buttons and grants the window, and only it, the few
//! window permissions those buttons and dragging need.

use tauri::ipc::CapabilityBuilder;

/// The identifier of the capability that lets the factory's window move and size itself.
pub const CAPABILITY: &str = "factory-window-frame";

/// Everything the title bar needs, and nothing else: dragging by the bar (and its double click),
/// the three buttons, and whether the window is maximized for the button's icon.
pub const PERMISSIONS: [&str; 6] = [
    "core:window:allow-start-dragging",
    "core:window:allow-internal-toggle-maximize",
    "core:window:allow-minimize",
    "core:window:allow-toggle-maximize",
    "core:window:allow-is-maximized",
    "core:window:allow-close",
];

/// The pages that may use the title bar's permissions: the app's own start page, a local backend on
/// the loopback address (any port: it gets a free one, ADR-0030) and the team server's origin.
pub fn remote_urls(server: Option<&str>) -> Vec<String> {
    let mut urls = vec!["http://127.0.0.1:*".to_string()];
    if let Some(server) = server {
        urls.push(server.trim_end_matches('/').to_string());
    }
    urls
}

/// The capability for the factory's window (`window`) and the pages of [`remote_urls`].
pub fn capability(window: &str, server: Option<&str>) -> CapabilityBuilder {
    let mut capability = CapabilityBuilder::new(CAPABILITY).window(window);
    for url in remote_urls(server) {
        capability = capability.remote(url);
    }
    for permission in PERMISSIONS {
        capability = capability.permission(permission);
    }
    capability
}

/// The script the app gives the factory's window: `window.factoryDesktop` with `window`
/// (`minimize`, `toggleMaximize`, `isMaximized`, `close`, each on the calling window only) and, for
/// a local backend, `openSetup` (`setup::OPEN_SETUP`). "Close" asks "Hide" or "Quit" (AC9).
pub fn window_script(open_setup: Option<&str>) -> String {
    let setup = open_setup.map(|open| format!(", openSetup: {open}")).unwrap_or_default();
    format!(
        "(() => {{ \
           const call = (command) => window.__TAURI_INTERNALS__.invoke('plugin:window|' + command); \
           window.factoryDesktop = Object.freeze({{ \
             window: Object.freeze({{ \
               minimize: () => call('minimize'), \
               toggleMaximize: () => call('toggle_maximize'), \
               isMaximized: () => call('is_maximized'), \
               close: () => call('close') \
             }}){setup} \
           }}); \
         }})();"
    )
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn permissions_should_be_only_window_moves_and_never_more() {
        assert!(PERMISSIONS.iter().all(|p| p.starts_with("core:window:allow-")));
        assert!(!PERMISSIONS
            .iter()
            .any(|p| p.contains("destroy") || p.contains("create") || p.contains("set-")));
    }

    #[test]
    fn remote_urls_when_local_should_be_the_loopback_address_on_any_port() {
        assert_eq!(remote_urls(None), vec!["http://127.0.0.1:*"]);
    }

    #[test]
    fn remote_urls_with_a_team_server_should_add_its_origin() {
        assert_eq!(
            remote_urls(Some("https://factory.example.com/")),
            vec!["http://127.0.0.1:*", "https://factory.example.com"]
        );
    }

    #[test]
    fn window_script_should_give_the_window_buttons_without_a_label() {
        let script = window_script(None);
        assert!(script.contains("window.factoryDesktop = Object.freeze("));
        for command in ["'minimize'", "'toggle_maximize'", "'is_maximized'", "'close'"] {
            assert!(script.contains(command), "{command}");
        }
        // No label: each call acts on the calling window, never on the wizard or the close window.
        assert!(!script.contains("label"));
        assert!(!script.contains("openSetup"));
    }

    #[test]
    fn window_script_for_a_local_backend_should_add_open_setup() {
        let script = window_script(Some(crate::setup::OPEN_SETUP));
        assert!(script.contains(&format!("openSetup: {}", crate::setup::OPEN_SETUP)));
    }
}
