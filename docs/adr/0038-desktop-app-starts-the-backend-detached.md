# ADR-0038: The desktop app starts the backend detached and shows it in a plain webview

- **Status:** Accepted; closing the window and "Quit" superseded by ADR-0063
- **Date:** 2026-12-09
- **Requirements:** REQ-017, REQ-018, QUAL-005

## Context

ADR-0020 chose Tauri 2 with the backend as a sidecar. It left open how the app starts the
backend so that it outlives the window, where the backend's files go when it is not run from
a checkout, how "Stop backend" works, and what the UI in the webview may do with Tauri.

## Decision

- `desktop/` holds the app: `src-tauri/` (Rust, Tauri 2.13), `dist/index.html` (the start
  page while the backend comes up) and `scripts/build-backend.mjs`, which publishes the
  backend self-contained and single-file as `binaries/factory-backend-<target triple>` and
  stages its files as resources in `resources/backend/` (`appsettings.json`, `wwwroot/ui`,
  `factory/`, the demo repository).
- **Start.** The app reads `backend.json` in the state folder and asks `/healthz`. When no
  backend answers it starts the sidecar with `std::process::Command`, detached (its own
  process group on Linux, a new process group without a console on Windows), with
  `Factory:Hosting=Desktop`, `Factory:Secrets=Protected`, the resources as content root, the
  data in `%LOCALAPPDATA%\SoftwareFactory\data` or `~/.local/share/software-factory`, and the
  user's copy of `factory/` there (copied once, never overwritten). Output goes to
  `backend.log` in the state folder. Not the shell plugin: a sidecar it spawns is the app's
  child, and the backend must live on when the app quits.
- **Window.** The app opens `<url>/#token=<token>` (ADR-0030). The page gets no Tauri
  capabilities: it is the same UI as in a browser, and a remote page cannot reach the app.
- **Tray.** "Open" (starts the backend again if needed), "Stop backend" and "Quit". The
  tooltip says whether the backend runs. Closing the window keeps the app in the tray;
  "Quit" ends the app, and the backend keeps running for the night.
- **Stop.** `POST /api/backend/stop` with the token and `X-Factory-Request` stops a desktop
  backend as on Ctrl+C; any other hosting answers 404. No process killing: the night runner
  marks interrupted runs at the next start either way (REQ-004), but a clean stop deletes
  `backend.json` and the lock.
- **Team server (AC7).** `desktop.json` in the state folder with `"serverUrl": "https://…"`
  makes the app show that server instead, and starts no backend.
- **One app per user.** `tauri-plugin-single-instance`: a second start opens the first one's
  window. One backend per user stays the backend's own lock (ADR-0030).
- **Bundles.** NSIS per user (`installMode: currentUser`) on Windows; .deb and AppImage on
  Ubuntu. CI builds and tests the app on `windows-latest` and `ubuntu-24.04` and keeps the
  installers as artifacts.

- **Licenses (QUAL-012).** The app compiles in one crate under a copyleft license,
  option-ext (MPL-2.0, file-level), unmodified, through Tauri's `dirs`. That is accepted:
  MPL-2.0 asks only that its own files stay available, which crates.io does, and the notice
  is in `THIRD-PARTY-NOTICES.md`. The other MPL-2.0 crates (cssparser, selectors) run only in
  build-time macros.

## Alternatives

- **The shell plugin's `sidecar()`.** Rejected for the start, see above.
- **Killing the backend's process id for "Stop backend".** Rejected: on Windows it cannot
  stop a console-less process gracefully.
- **A connect-to-server dialog.** Deferred to the first-run wizard (REQ-017 AC5); the
  setting file does the same now.

## Consequences

- The installers are not signed (REQ-017 open question).
- The first-run wizard (AC5) and the logon task are still to do.
- On Linux the tray needs a StatusNotifier host (GNOME needs the AppIndicator extension).
