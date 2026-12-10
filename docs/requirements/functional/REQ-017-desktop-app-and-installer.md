## REQ-017: Desktop app and installer

- **Status:** Accepted
- **Milestone:** 10
- **Rationale:** A developer should get the factory running on a PC with one installer and keep it working through the night without a terminal (ADR-0020).

### User story

As a developer, I want to install the factory with one installer and open it as a desktop app, so that I can use it without the .NET SDK and it keeps running the night after I close the window.

### Acceptance criteria

1. One per-user installer (no admin rights) installs the desktop app, the backend and the default `factory/` configuration; no .NET SDK or Node is needed to run it.
2. Opening the app starts the backend when none is running and shows the overview; closing the window leaves the backend running.
3. The backend listens on the loopback address only; a request without the per-start token, or with a `Host` other than `localhost` or `127.0.0.1`, is refused.
4. The port and the token are written to a file only the signed-in user can read.
5. A first-run wizard checks that git is installed, sets the mode (demo or real), stores tokens through the secrets provider, sets the night window and turns the start-at-logon task on or off.
6. A tray icon shows whether the backend runs and offers "Open" and "Stop backend". "Stop backend" calls `POST /api/backend/stop` with the token of this start, which answers 202 and, once that answer is sent, stops the backend as on Ctrl+C; any other hosting answers 404.
7. The app can connect to a team server (REQ-018) by URL instead of a local backend.
8. Only one backend runs per user, however often the app or the logon task starts it.

### Progress

- **AC3, AC4 and AC8 are built** (`Factory:Hosting=Desktop`, ADR-0030) and tested in
  `DesktopHosting.feature` and `Web/DesktopHostingTests`. The webview opens
  `<url>/#token=<token>` from `backend.json`, and the UI sends the token as a bearer
  header.
- **AC5's secrets provider is built** (`Factory:Secrets=Protected`, filled by
  `Factory.Web secrets set <name>` until the wizard exists). The wizard is not.
- **AC2, AC6 and AC7 are built** in the Tauri app (`desktop/`, ADR-0038): it starts the
  backend detached when none answers and opens the overview; closing the window or quitting
  leaves the backend running; the tray has "Open", "Stop backend" (`POST /api/backend/stop`,
  `DesktopHosting.feature`) and "Quit"; `desktop.json` with `serverUrl` shows a team server.
  Tried on Ubuntu 24.04 from the .deb under Xvfb; on Windows CI builds and tests it.
- **AC1 is built in part**: the NSIS per-user installer (Windows) and the .deb and AppImage
  (Ubuntu) contain the app, the self-contained backend and the default `factory/`. The
  first-run wizard (AC5) and signing are not.

### Building

`cd desktop && npm ci && npm run build` (needs the .NET SDK, Node and Rust; on Ubuntu the
WebKitGTK and AppIndicator development packages). Details in `docs/desktop-and-server.md`.

### Out of scope

- Automatic updates.
- macOS notarisation and Linux packages beyond what Tauri builds by default.

### Open questions

- Which code-signing certificate signs the installer.
