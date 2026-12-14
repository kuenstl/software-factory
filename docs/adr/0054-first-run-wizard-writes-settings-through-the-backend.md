# ADR-0054: The first-run wizard writes a settings file through the backend's `setup` command

- **Status:** Accepted; the name check before a token is stored amended by ADR-r3vr
- **Date:** 2026-12-11
- **Requirements:** REQ-017 (AC5), REQ-031 (AC6), QUAL-005

## Context

The desktop app always started its backend in demo mode: the bundled `appsettings.json` says
`Mode=Demo`, and nothing a user could edit said otherwise. Real mode needed `Factory:*`
settings in environment variables or next to the installed backend, and tokens through
`Factory.Web secrets set <name>`. A backend started with half of it refused to start and
listed the problems, but only in `backend.log`. A developer opening the app did not learn what
real mode needs or what was missing on their machine.

REQ-017 AC5 asks for a first-run wizard. Three things had to be decided: where the wizard
runs, where the settings it collects are kept, and how tokens get from the wizard into the
protected store without showing up on a command line or in a file.

## Decision

- **The wizard is a page of the desktop app itself** (`desktop/dist/setup.html`), not of the
  backend's UI. It calls the app's Tauri commands, which Tauri 2 accepts only from the app's
  own (local) pages: the backend's UI at `http://127.0.0.1:<port>` cannot reach them
  (`docs/api-notes.md`). The commands also check that the setup window called them. The app shows
  the wizard on its first start with a local backend (`setupDone` in `desktop.json`) and from
  the tray's "Set up…".
- **The backend's executable does the work**, so there is one implementation of the rules:
  - `setup check` prints, as JSON, what real mode still needs: the issue tracker, source control,
    build server, agent and tokens, plus the hosting problems of `RealMode`
    (`RealModeReadiness`). It reads the configuration without the bundled `appsettings*.json`,
    so the demo's `ACME` project does not count as configured. It reads only the names of
    stored secrets and creates no file.
  - `setup save` reads the non-secret settings as JSON from standard input, refuses unknown
    fields and addresses that are not `https://`, and merges them into
    `<DataDirectory>/settings.json` (owner-only), keeping anything else written there.
  - Tokens go through the existing `secrets set <name>`, with the value on standard input. The
    app accepts only names `setup check` asks for, and only one-line values.
- **`settings.json` sits between the bundled settings and the environment.** `Program.cs`
  adds it right after the last JSON source: it overrides `appsettings.json`, while environment
  variables and the desktop app's own arguments (`--Factory:Hosting=Desktop`,
  `--Factory:Secrets=Protected`, the folders) still override it.
- **The mode changes last.** Saving the systems leaves `Factory:Mode` as it is; "Start in real
  mode" (offered only when the check names nothing) saves `Mode=Production`, stops a running
  backend, waits until it no longer answers and starts it again.

## Alternatives

- **A wizard page in the Svelte UI with write endpoints in the API.** It would need the
  backend to run first, could not restart itself into another mode, and would put a token
  write path into the API that every page of the UI could reach.
- **The Tauri app writes the settings and secrets itself.** It would duplicate the
  validation and the Data Protection format of `ProtectedSecretStore` in Rust.
- **Command-line arguments for the settings.** The app would have to keep them somewhere
  anyway; a file is what a user can read and fix.

## Consequences

- A developer gets from the installer to real mode without a terminal, and sees what is still
  missing before the backend refuses to start.
- The same `setup check` serves a terminal user: `Factory.Web setup check` with the backend's
  arguments.
- `settings.json` is a second place for settings beside environment variables; the precedence
  above is documented in `docs/desktop-and-server.md`.
- The night window and the start-at-logon task of AC5 are still open.
