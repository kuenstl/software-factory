# ADR-0065: Closing the window asks Hide or Quit

- **Status:** Superseded by ADR-0067
- **Date:** 2026-12-11
- **Requirements:** REQ-017 (AC9)

## Context

ADR-0038 kept the app in the tray when its window closed, and its "Quit" left the backend
running for the night. Closing the window therefore only hid it. That surprised users: GNOME
shows no tray icon by default, so the app seemed gone while it and the backend still ran, and
nothing said how to really exit. Neither the window nor the tray offered a way to stop both.

## Decision

This supersedes ADR-0038's "Closing the window keeps the app in the tray; 'Quit' ends the app,
and the backend keeps running for the night". The rest of ADR-0038 stands.

- **Closing the factory's window asks.** The app catches `WindowEvent::CloseRequested` for the
  factory's window, keeps it open (`prevent_close`) and shows a native message dialog with
  "Hide", "Quit" and "Cancel" (`tauri-plugin-dialog`, from Rust only).
  - **Hide** hides the window. The app stays in the tray (Windows: the notification area) and the
    backend keeps running for the night. Starting the app again opens the window (single
    instance), which also works where no tray shows.
  - **Quit** stops a local backend (`POST /api/backend/stop`, as "Stop backend") and exits the
    app. With a team server only the app exits: there is no backend on this PC to stop.
  - **Cancel**, Escape or closing the dialog keep the window open. A third button and not only
    two: the dialog's own "cancel" answer must never mean "Quit".
- **The tray's "Quit"** does the same as the dialog's "Quit": one behaviour, named "Quit".
- **The wizard's window closes without asking**, as before.
- **When the app closes the factory's window itself** (after "Stop backend", when the wizard
  opens), it destroys the window instead of closing it, so nothing asks.
- **The dialog plugin's commands are not granted to any page.** The app defines no
  capabilities, so neither the start page nor the backend's UI can call them (ADR-0038,
  ADR-0054).

The choice and the dialog's text are a small pure module (`desktop/src-tauri/src/closing.rs`)
with Rust tests; the window events are not reachable from xUnit or Reqnroll.

## Alternatives

- **Keep hiding silently and only rename the tray item.** Rejected: on GNOME there is no tray
  item to find.
- **A page of our own as the dialog.** Rejected: more UI to build and test for one question; the
  native dialog looks right on Windows and Ubuntu.
- **Two buttons, "Hide" and "Quit".** Rejected: the plugin reports a dismissed two-button dialog
  as its second button, which would stop the backend on Escape.
- **Remember the choice ("Don't ask again").** Deferred until someone asks for it.

## Consequences

- Quitting now ends the night's runs of a local backend. To keep them, choose "Hide".
- The app depends on `tauri-plugin-dialog` (and through it `rfd` and `tauri-plugin-fs`), all
  MIT or Apache-2.0.
- CI does not run the window: the dialog was tried on Ubuntu 24.04 under Xvfb; Windows needs a
  manual check of the installer.
