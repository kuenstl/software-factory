# ADR-0056: The factory's window opens the wizard through an address the app catches

- **Status:** Accepted
- **Date:** 2026-12-11
- **Requirements:** REQ-017 (AC5.6), REQ-036 (AC2)

## Context

After its first start, the desktop app opened the first-run wizard (ADR-0054) only from the
tray's "Set up…". GNOME shows no tray icons by default, so on Ubuntu a developer who started in
demo mode had no way to get to real mode. The factory's window shows the backend's UI at
`http://127.0.0.1:<port>`, a remote origin to Tauri, and ADR-0054 relies on remote pages not
being able to call the app's commands.

## Decision

- The app gives the factory's window, and only that window of a local backend, an initialisation
  script that defines `window.factoryDesktop.openSetup()`. The function navigates to the address
  `/desktop/setup`.
- The window's navigation handler (`on_navigation`) catches a navigation to that path, cancels
  it and opens the wizard as "Set up…" does. The wizard opens on another thread, so the window is
  not closed inside its own navigation callback.
- The UI shows "Switch to real mode" only in demo mode and only when `window.factoryDesktop` is
  there. In a browser it is not there, so the button is not shown.
- No capability is granted to the remote origin, so the backend's UI can still not call
  `setup_state`, `save_settings`, `store_secret` or `finish_setup`. The most a page in the window
  can do with the address is open the wizard, which changes nothing until a person finishes it.

## Alternatives

- **A `remote` capability for one new command.** This would give the backend's origin, and every
  page that origin serves, a door into the app's command layer. The wizard's commands would then
  be guarded only by their own window check.
- **The UI tells the user to use the tray.** That was the state before, and it does not help a
  desktop without tray icons.
- **Detecting the app from `/api/health`'s `hosting`.** A browser on the same desktop backend
  would show a button that does nothing.

## Consequences

- The wizard is reachable on every desktop, with or without a tray.
- `/desktop/setup` is reserved: the UI must never have a route there. In a browser the backend
  answers it with the UI, which shows its "not found" page.
- The name `factoryDesktop.openSetup` is a contract between Rust and TypeScript. The scenario in
  `FirstRunSetup.feature` checks that both sides use it.
