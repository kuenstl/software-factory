# ADR-0020: Desktop app with Tauri and the backend as a per-user sidecar

- **Status:** Accepted; CORS for the Tauri origins is superseded by ADR-0030
- **Date:** 2026-12-07
- **Requirements:** REQ-017, QUAL-005, QUAL-010

## Context

A developer should install the factory on a PC with one installer: no .NET SDK,
no `dotnet run`. The night runs must continue when the window is closed. Secrets
are protected per Windows user (DPAPI) and the audit log names that user.

## Decision

- `desktop/` holds a Tauri 2 app. Its webview shows the SvelteKit UI (ADR-0019).
- The backend is published self-contained and single-file and shipped as a Tauri
  sidecar (`bundle.externalBin`). It runs as the signed-in user, never as a
  service, so the DPAPI-user secrets provider and `Environment.UserName` keep
  working.
- Desktop hosting (`Factory:Hosting=Desktop`) binds `127.0.0.1` on a free port,
  creates a random token per start and writes port and token to a file only the
  user can read under `%LOCALAPPDATA%\SoftwareFactory\` (`$XDG_STATE_HOME` on
  Linux). The API then needs `Authorization: Bearer <token>` and a loopback
  `Host` header (against DNS rebinding); CORS allows only the Tauri origins.
- The app starts the backend detached when none answers on `/healthz`, so it
  survives closing the window. One backend per user (lock file). An optional
  per-user Scheduled Task starts the backend at logon for the night.
- The installer is Tauri's NSIS bundle, installed per user without admin rights.
  A first-run wizard in the UI checks git, sets the mode, stores tokens with the
  secrets provider and sets the night window and the logon task.
- The app can instead connect to a team server (ADR-0021) by URL.

## Alternatives

- A Windows Service on every PC: needs admin rights and a service account, and
  per-user DPAPI no longer applies.
- Electron: larger installer and runtime; Tauri uses the system webview (WebView2
  on Windows).

## Consequences

- A Rust toolchain is needed to build the desktop app, not to run it.
- Tauri, its sidecar and shell plugin APIs must be verified and recorded in
  `docs/api-notes.md` before use (AGENTS.md rule 2).
- Another local process of the same user can read the token file; that user
  could already read the database (RISK-001). Other users and web pages cannot.
