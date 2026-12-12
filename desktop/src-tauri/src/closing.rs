//! Closing the factory's window asks "Hide" or "Quit" (REQ-017 AC9, ADR-0065, ADR-0067). The
//! question is the app's own page (`dist/close.html`) in a small window; only the choice and what
//! the page is told live here. `lib.rs` opens the window and acts on the choice.

/// What the user chose in the close window.
#[derive(Debug, PartialEq, Eq)]
pub enum Choice {
    /// Hide the window; the app stays in the tray and a local backend keeps running.
    Hide,
    /// Stop a local backend and exit the app.
    Quit,
    /// "Cancel", Escape, the close window closed, or anything else: the window stays open.
    Stay,
}

/// Only the factory's window asks; the first-run wizard and the close window close without asking.
pub fn asks_on_close(label: &str) -> bool {
    label == crate::WINDOW
}

/// The page's answer. Anything but "hide" or "quit" keeps the window, so nothing but the "Quit"
/// button stops the backend.
pub fn choice(answer: &str) -> Choice {
    match answer {
        "hide" => Choice::Hide,
        "quit" => Choice::Quit,
        _ => Choice::Stay,
    }
}

/// Runs before the close page: with a team server there is no backend on this PC to stop, and the
/// page says so.
pub fn script(local_backend: bool) -> String {
    format!("window.factoryClose = {{ localBackend: {local_backend} }};")
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn asks_on_close_for_the_factory_window_should_be_true() {
        assert!(asks_on_close(crate::WINDOW));
    }

    #[test]
    fn asks_on_close_for_the_setup_or_close_window_should_be_false() {
        assert!(!asks_on_close(crate::SETUP_WINDOW));
        assert!(!asks_on_close(crate::CLOSE_WINDOW));
    }

    #[test]
    fn choice_when_hide_or_quit_should_be_that_choice() {
        assert_eq!(choice("hide"), Choice::Hide);
        assert_eq!(choice("quit"), Choice::Quit);
    }

    #[test]
    fn choice_when_cancelled_or_unknown_should_keep_the_window() {
        assert_eq!(choice("stay"), Choice::Stay);
        assert_eq!(choice(""), Choice::Stay);
        assert_eq!(choice("Quit"), Choice::Stay);
    }

    #[test]
    fn script_should_tell_the_page_whether_a_local_backend_runs() {
        assert_eq!(script(true), "window.factoryClose = { localBackend: true };");
        assert_eq!(script(false), "window.factoryClose = { localBackend: false };");
    }
}
