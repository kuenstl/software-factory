//! Closing the factory's window asks "Hide" or "Quit" (REQ-017 AC9, ADR-0063). Only the choice and
//! the dialog's text live here; `lib.rs` shows the dialog and acts on the choice.

use tauri_plugin_dialog::MessageDialogResult;

pub const HIDE: &str = "Hide";
pub const QUIT: &str = "Quit";
pub const CANCEL: &str = "Cancel";

/// What the user chose in the dialog.
#[derive(Debug, PartialEq, Eq)]
pub enum Choice {
    /// Hide the window; the app stays in the tray and a local backend keeps running.
    Hide,
    /// Stop a local backend and exit the app.
    Quit,
    /// "Cancel", or the dialog closed without a choice: the window stays open.
    Stay,
}

/// Only the factory's window asks; the first-run wizard closes without asking.
pub fn asks_on_close(label: &str) -> bool {
    label == crate::WINDOW
}

/// The button the dialog returned. Anything but "Hide" or "Quit" keeps the window, so a dialog
/// closed with Escape never stops the backend.
pub fn choice(result: &MessageDialogResult) -> Choice {
    match result {
        MessageDialogResult::Custom(button) if button == HIDE => Choice::Hide,
        MessageDialogResult::Custom(button) if button == QUIT => Choice::Quit,
        _ => Choice::Stay,
    }
}

/// The dialog's text: with a team server there is no backend on this PC to stop.
pub fn message(local_backend: bool) -> &'static str {
    if local_backend {
        "Hide keeps Software Factory in the tray and the backend running, so tonight's runs go on. \
         Start the app again to open the window.\n\nQuit stops the backend and exits."
    } else {
        "Hide keeps Software Factory in the tray. Start the app again to open the window.\n\n\
         Quit exits the app; the team server keeps running."
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn asks_on_close_for_the_factory_window_should_be_true() {
        assert!(asks_on_close(crate::WINDOW));
    }

    #[test]
    fn asks_on_close_for_the_setup_window_should_be_false() {
        assert!(!asks_on_close(crate::SETUP_WINDOW));
    }

    #[test]
    fn choice_when_hide_or_quit_should_be_that_choice() {
        assert_eq!(choice(&MessageDialogResult::Custom(HIDE.into())), Choice::Hide);
        assert_eq!(choice(&MessageDialogResult::Custom(QUIT.into())), Choice::Quit);
    }

    #[test]
    fn choice_when_cancelled_or_dismissed_should_keep_the_window() {
        assert_eq!(choice(&MessageDialogResult::Custom(CANCEL.into())), Choice::Stay);
        assert_eq!(choice(&MessageDialogResult::Cancel), Choice::Stay);
        assert_eq!(choice(&MessageDialogResult::Ok), Choice::Stay);
    }

    #[test]
    fn message_with_a_team_server_should_not_offer_to_stop_a_backend() {
        assert!(message(true).contains("Quit stops the backend"));
        assert!(!message(false).contains("stops the backend"));
        assert!(message(false).contains("team server keeps running"));
    }
}
