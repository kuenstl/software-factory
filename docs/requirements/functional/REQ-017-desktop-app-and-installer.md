## REQ-017: Desktop app and installer

- **Status:** Accepted
- **Milestone:** 10
- **Rationale:** A developer should get the factory running on a PC with one installer and keep it working through the night without a terminal (ADR-0020).
- **Gherkin:** `Acceptance/Features/DesktopHosting.feature` (AC3, AC4, AC6 stop, AC8), `Acceptance/Features/FirstRunSetup.feature` (AC5, AC5.6, AC10 window controls)
- **Tests:** `Web/DesktopHostingTests`, `Web/ProtectedSecretStoreTests`, `Web/SecretsCommandTests` (AC5 secrets), `Web/SetupCommandTests`, `Web/RealModeReadinessTests`, `Web/RepositoryUrlTests`, `Web/RepositoryLookupTests`, `Web/AgentDetectionTests` (AC5 wizard); Vitest `ui/src/lib/onboarding.test.ts` (`modeLine`: "Set up…"), `ui/src/lib/desktop.test.ts` (AC5.6 "Switch to real mode", "Run setup again", AC10 `desktopWindow`); Vitest `ui/src/lib/api.test.ts` (desktop token); `node --test` in `desktop/` (`test/repository-url.test.mjs`: the wizard's address check, AC5.2; `test/repository-lookup.test.mjs`: only the answer for the address as it is now; `test/installer-art.test.mjs`: AC1, the installer's icon, bitmaps, hooks and template exist, the bitmaps are ones NSIS reads, the template has only the welcome, files and finish pages and calls the hooks, which close the app and the backend before installing, keep the earlier backend's folder until the new one is written, remove the factory's folder with the application data, and ask before an older setup replaces a newer version); Rust `closing::tests` (AC9: which window asks, Hide, Quit, Cancel, the team server's text), `frame::tests` (AC10: the permissions, the pages they apply to, the window script); `node --test` in `desktop/` (`test/release-version.test.mjs`: AC11, the version a tag gives; `test/loading-game.test.mjs`: AC12, the scene's rules; `test/release-version.test.mjs` also AC13, the updater's settings of a release; `test/update-manifest.test.mjs`: AC13, the release's `latest.json`; `test/release-notes.test.mjs`: AC13, the notes as Markdown without HTML); Rust `update::tests` (AC13: when the app updates, what the tray and the window say, the download's progress and how often the window hears of it), `backend::tests` (AC13: whether the backend's process still runs, by its number and name); CI job `desktop` on Windows: `desktop/scripts/smoke-windows.ps1` (AC1: silent install without admin rights under `%LOCALAPPDATA%`, the installed backend without .NET or Node, the app starts, the same installer run again over the running app replaces it without leaving the earlier backend's files and the app starts again, the uninstaller removes it and, with `/DELETEAPPDATA`, the factory's folder; AC3: the installed backend on loopback refuses `/api` without the token)
- **Implementation:** `Factory.Web/Hosting/Desktop/*`, `Factory.Web/Hosting/ProtectedSecretStore.cs`, `Factory.Web/Hosting/SecretsCommand.cs`, `ui/src/lib/api.ts` (`adoptToken`, `authorization`), `ui/src/routes/+layout.ts`, `Factory.Web/Api/BackendEndpoints.cs` (AC6 stop); the Tauri app `desktop/src-tauri/src/*` with its Rust tests (`cargo test`: paths, `backend.json`, loopback HTTP, start arguments, `factory/` copy, `desktop.json`), `desktop/scripts/build-backend.mjs`, AC1's installer look `desktop/src-tauri/nsis/` (bitmaps drawn by `desktop/scripts/installer-art.mjs`, the pages in `installer.nsi`, a copy of Tauri's template, the look and the backend's stop in `hooks.nsh`, ADR-4dkg), CI job `desktop` (Windows and Ubuntu installers); first-run wizard `desktop/dist/setup.html`, `setup.js`, `repository-url.js`, `repository-lookup.js`, `Factory.Web/Hosting/RepositoryLookup.cs` (AC5.2 `setup reach`), `desktop/src-tauri/src/setup.rs` (Rust tests: sidecar commands, token on standard input); AC9 `desktop/src-tauri/src/closing.rs` and `lib.rs` (`ask_on_close`, `quit`), `Factory.Web/Hosting/SetupCommand.cs`, `UserSettings.cs`; AC10 `desktop/src-tauri/src/frame.rs`, `desktop/dist/index.html`, AC12 `desktop/dist/loading-game.js`, `ui/src/lib/components/TitleBar.svelte`; AC11 `desktop/scripts/release-version.mjs`, CI jobs `desktop` and `release` (ADR-w4gg, ADR-jk8h); AC13 `desktop/src-tauri/src/update.rs` and `lib.rs` (`look_for_update`, `update_state`, `install_update`), `desktop/dist/update.html`, `desktop/dist/release-notes.js`, `desktop/scripts/release-version.mjs` (`releaseConfig`), `desktop/scripts/update-manifest.mjs`, CI jobs `desktop` and `release` (ADR-42kt); AC5.6 `ui/src/lib/desktop.ts`, `ui/src/routes/+layout.svelte`, `ui/src/routes/start/+page.svelte`, `ui/src/routes/health/+page.svelte`; night window and logon task not yet

### User story

As a developer, I want to install the factory with one installer and open it as a desktop app, so that I can use it without the .NET SDK and it keeps running the night after I hide the window.

### Acceptance criteria

1. One per-user installer (no admin rights) installs the desktop app, the backend and the default `factory/` configuration; no .NET SDK or Node is needed to run it. On Windows the installer looks like the factory (DESIGN.md, ADR-4dkg): the app's icon, a Künstl green sidebar with the mark and the name on the welcome and finish pages, the mark at the right of every other page's header, and the copyright where NSIS would name itself. No page is grey: the window and every page, the uninstaller's included, are white with the factory's ink, titles in Künstl green and Windows' own font. It asks nothing it does not need: the welcome page's button is "Install", the files page goes on to the finish page by itself, and the finish page offers "Open Software Factory now" and a desktop shortcut; there is no page for the folder, the start menu folder or a reinstall, and an install over an earlier version replaces it. Before it replaces or removes files it closes the app and the backend, asking first when someone runs it by hand. Run by hand over a newer version, it asks first whether to install the older one, "No" being the default (ADR-f6rb). The earlier backend's files are kept aside until every new file is written, then removed, and put back when the install fails. The uninstaller's "Delete the application data" also removes the factory's own folder (`%LOCALAPPDATA%\SoftwareFactory`: the database, the stored tokens and their key ring, `backend.json`, the settings and the log), never in an update.
2. Opening the app starts the backend when none is running and shows the overview; hiding the window (AC9) leaves the backend running.
3. The backend listens on the loopback address only; a request without the per-start token, or with a `Host` other than `localhost` or `127.0.0.1`, is refused.
4. The port and the token are written to a file only the signed-in user can read.
5. A first-run wizard checks that git is installed, sets the mode (demo or real), stores tokens through the secrets provider, sets the night window and turns the start-at-logon task on or off. In detail (ADR-0054):
   1. The app shows the wizard instead of the factory on its first start with a local backend (a data folder with no factory database yet: an install that ran before goes on as it did), and again from the tray's "Set up…"; with a team server (AC7) it offers none.
   2. Real mode asks for the repository as one address, as the browser or `git clone` shows it (ADR-0059): `https://github.com/owner/repo` (any other host with `owner/repo` is a GitHub Enterprise Server) or a Bitbucket Data Center clone or browser address. The backend derives the system, the owner (Bitbucket: project key), the name, the API address and the address for git; the wizard asks for no API endpoint. A GitHub address also sets GitHub Issues and GitHub Actions, a Bitbucket address Jira and TeamCity, whose addresses and the Jira project key the wizard then asks for (with GitHub, an optional "other systems" choice offers them). Addresses must be `https://`; an address that names no repository, a Bitbucket Cloud address or one with credentials is refused with the reason. The address is required: the wizard checks it as it is typed, with the backend's rules, shows a check mark and what it names (system, server, owner and repository) or a cross and the reason, and offers "Continue" only for an address it accepts; `setup save` checks it again. Then it asks git whether a repository answers there (`setup reach`, `git ls-remote` on the clone address, isolated and without prompts, ADR-nqp9) and says so: a check mark only when one answers; a cross, "not found, or private", when git says it is missing or needs a sign-in; and git's reason, without a mark, when the server cannot be reached. Each change of the address starts a new lookup, and an answer for an earlier address is never shown. "Continue" stays offered after a cross, because a private repository answers only with the token stored in the wizard's last step. "Continue" saves the address and asks for the new check without looking for the agents again (`setup check --without-agents`): the next step shows the ones found when the wizard opened, and "Look for the tools again" there asks anew. While a step's button waits for the backend it says what it is doing ("Saving…"), and while the wizard first looks at this machine it says so. It does not offer the build-agent executor, which a desktop backend cannot serve (REQ-031 AC4).
   3. The agent is chosen among the command-line tools found on this machine: the wizard shows the Copilot CLI and the Claude CLI, whether each is found (and, for Claude, signed in: `claude auth status`; the two tools are asked side by side, but each one question at a time, as every start of the Claude CLI may write its `~/.claude.json`, which on Windows fails while another start holds it), and asks for no token or key for them. For Copilot it saves the CLI's path (`Factory:Executors:CopilotSdk:CliPath`), so the SDK shipped with the app drives the installed CLI and its signed-in user; for Claude it sets `Factory:Executors:Claude:Runtime=Cli` (REQ-014 AC18). "Claude with an Anthropic API key" stays available. It then asks for exactly the tokens the chosen systems need, one password field each, and stores each through `secrets set <name>` with the value on standard input. The Jira token is asked for beside the Jira address and project key, the TeamCity token beside the TeamCity address, and both are stored when that step is saved; the last step lists every token and stores the others (ADR-r3vr). Before it stores a token, the app checks the name against `setup check --without-agents`, so a store waits for the agent tools at most once. While a token is stored the button says so, and the value stays in its field until it is stored. It shows whether a token is stored, never its value, and writes no token to a settings file. A chosen CLI that is not installed, or Claude not signed in, keeps real mode from starting, with the command to run.
   4. Before it starts real mode it lists what real mode still needs (REQ-031 AC6); "Start in real mode" is offered only when nothing is missing. It also names settings an environment variable or argument sets over the wizard's, and does not offer real mode while `Factory:Mode` is one of them. Starting restarts a running backend with the new settings.
   5. The settings go to `settings.json` in the data folder, which the backend reads over its bundled `appsettings.json`. The mode changes only when the wizard is finished and the running backend has stopped and its process has ended (one still running a minute after it was asked to stop is ended, as in AC13), so a wizard left half-way, or a backend that cannot be stopped, changes nothing. A settings file that cannot be read is never overwritten: the wizard names it and the problem.
   6. The wizard can be opened from the app's window, not only from the tray, because some desktops (GNOME by default) show no tray icons. In demo mode on a local backend, the factory's window shows a "Switch to real mode" button beside the "Demo mode" badge and on the getting-started page (REQ-036 AC2). In real mode on a local backend, the getting-started page and the health and settings page show "Run setup again" instead, which opens the wizard at its first step with the saved settings, so the setup can be changed without the tray. Both open the wizard as "Set up…" does. The UI in a browser shows no such button, and the backend's UI gets no way to call the wizard's commands (ADR-0057).
6. A tray icon shows whether the backend runs and offers "Open" and "Stop backend". "Stop backend" calls `POST /api/backend/stop` with the token of this start, which answers 202 and, once that answer is sent, stops the backend as on Ctrl+C; any other hosting answers 404.
7. The app can connect to a team server (REQ-018) by URL instead of a local backend.
8. Only one backend runs per user, however often the app or the logon task starts it.
9. Closing the factory's window asks "Hide" or "Quit" (ADR-0065, ADR-0069). "Hide" hides the window: the app stays in the tray (Windows: the notification area) and a local backend keeps running; starting the app again opens the window. "Quit" stops a local backend and exits the app; with a team server (AC7) it only exits the app, as there is no backend to stop. "Cancel", or dismissing the dialog, keeps the window open. The tray's "Quit" does the same as the dialog's. The first-run wizard's window closes without asking.
10. The factory's window has no system title bar; the UI draws its own (ADR-0070). It carries "Minimize", "Maximize" (or "Restore") and "Close" on every desktop, GNOME included, and no title, since the sidebar's brand names the app. Under the bar the page scrolls, so its scrollbar starts below the bar and never covers "Close". Dragging the bar moves the window, a double click maximizes it, and "Close" asks as in AC9. The app's start page shows the same buttons until the UI loads. In a browser the UI shows no such bar. The backend's UI gets only the window permissions the bar needs, and no app command.
11. Pushing a tag `vMAJOR.MINOR.PATCH` publishes the installers of AC1 (Windows NSIS, Ubuntu .deb and AppImage), built from that commit with that version, as the tag's release on the repository's GitHub Releases page, where anyone who can see the repository downloads them without signing in to CI (ADR-w4gg). The release is created only when every CI job of the commit passed; a tag of another shape fails the build and releases nothing. The same release can be made without git: a manual run of the CI workflow on `main` with the version tag as its input builds it and creates the tag on the commit it built (ADR-jk8h); it publishes nothing when the tag already exists.
12. While the app's start page waits for the backend, it shows a small factory scene above "Starting the factory…" instead of the text alone: a robot runs a conveyor belt in front of a factory with smoking chimneys and turning gears and jumps the crates and gears that come along. It plays itself until someone presses Space or ↑ or clicks the scene; then they jump, a crate they hit ends the run ("Crate jam!") and the next jump starts a new one, keeping the best score. The title bar's buttons keep Space. It follows the system's light or dark scheme in DESIGN.md's colours; with reduced motion it is one still picture. A problem (AC2) replaces the scene with its text, and the UI replaces the page as soon as the backend answers.
13. The app updates itself from the releases of AC11 (ADR-42kt). A release's installers are signed for the updater, and the release carries `latest.json` with the version, the release's notes and, for the Windows NSIS setup, the AppImage and the .deb, the download address and the signature; a release whose installers are not all signed publishes nothing. The release stays a draft, which no app sees, until all its files, `latest.json` included, are up, so an app never finds a latest release without `latest.json`; a run that failed half-way leaves a draft, which running it again replaces. An app from a release asks for `latest.json` of the repository's latest release a little after it starts and every six hours. A newer version opens a small window of the app's own once per version and run, with the notes (their Markdown shown as headings, lists, bold, code and links, which open in the system's browser; never as HTML), the version installed and what updating costs ("Updating stops the backend for a moment; a run that is going on stops with it"), and "Update and restart" or "Later"; the tray then offers "Update to x.y.z…", and otherwise "Check for updates…", which asks at once and says whether the app is up to date or why the releases could not be asked. Nothing is installed without "Update and restart". It stops a local backend first and waits until its process has ended, not only until it stops answering, since it still holds its files while it finishes; a backend still running a minute after it was asked to stop is ended, and when even that fails nothing is installed. The window shows the download's progress in whole percent. It installs only an update whose signature matches the public key built into the app, then starts the new version, which starts its backend. A download or install that fails says why and starts the backend again, and also says why when the backend does not start again. With a team server (AC7) only the app is updated. Builds that are not releases neither ask nor offer updates, and the backend's UI cannot start one.

### Progress

- **AC3, AC4 and AC8 are built** (`Factory:Hosting=Desktop`, ADR-0030) and tested in
  `DesktopHosting.feature` and `Web/DesktopHostingTests`. The webview opens
  `<url>/#token=<token>` from `backend.json`, and the UI sends the token as a bearer
  header.
- **AC5's secrets provider is built** (`Factory:Secrets=Protected`, filled by
  `Factory.Web secrets set <name>`, which the wizard uses too).
- **AC5's wizard is built for git, the mode, the systems and the tokens** (AC5.1–5.5, ADR-0054):
  `desktop/dist/setup.html` over the app's commands (`desktop/src-tauri/src/setup.rs`), which run
  the backend's `setup check`, `setup save` and `secrets set`; the Jira and TeamCity tokens are
  asked for beside their addresses (ADR-r3vr). Tested in `FirstRunSetup.feature`,
  `Web/SetupCommandTests`, `Web/RealModeReadinessTests` and the Rust tests; tried on Ubuntu 24.04
  under Xvfb from demo to real mode. The night window and the start-at-logon task are not built yet.
- **AC5.6 is built**: the app gives its factory window `window.factoryDesktop.openSetup()`
  (`desktop/src-tauri/src/setup.rs`, ADR-0057), and the UI's "Switch to real mode" (demo mode) and "Run setup again" (real mode) call it
  (`ui/src/lib/desktop.ts`). Tested in `FirstRunSetup.feature` (the name both sides use), the Rust
  tests (the wizard's address) and Vitest (`desktop.test.ts`, `onboarding.test.ts`).
- **AC2, AC6 and AC7 are built** in the Tauri app (`desktop/`, ADR-0038): it starts the
  backend detached when none answers and opens the overview; the tray has "Open", "Stop
  backend" (`POST /api/backend/stop`, `DesktopHosting.feature`) and "Quit"; `desktop.json` with
  `serverUrl` shows a team server. Tried on Ubuntu 24.04 from the .deb under Xvfb; on Windows CI
  builds and tests it. On Windows Tauri's resource folder carries the `\\?\` prefix, with which
  ASP.NET's static files served none of the UI's scripts (401, a white window): the app passes the
  backend its folders without it (`paths::without_verbatim_prefix`).
- **AC9 is built** (ADR-0065, ADR-0069): closing the factory's window opens a small window of
  the app's own (`desktop/dist/close.html`) with "Hide", "Quit" and "Cancel", each saying what it
  costs; "Quit" there and in the tray stops a local backend and exits. The choice is tested in
  the Rust tests (`closing.rs`); the window events are not
  reachable from Reqnroll, so AC9 has no Gherkin scenario. Tried on Ubuntu 24.04 under Xvfb
  with a stand-in backend (Hide, a second start, Cancel, Quit, a team server, the wizard's
  window); not yet on Windows.
- **AC10 is built** (ADR-0070): the factory's window is frameless and the UI's `TitleBar`
  draws "Minimize", "Maximize" and "Close" over `window.factoryDesktop.window`. Tested in
  `FirstRunSetup.feature` (the names both sides use), Vitest (`desktopWindow`) and the Rust tests
  (`frame.rs`); the bar was checked in demo mode with the
  window controls stood in. The real window is not yet tried on Ubuntu or Windows.
- **AC1 is built in part**: the NSIS per-user installer (Windows) and the .deb and AppImage
  (Ubuntu) contain the app, the self-contained backend and the default `factory/`. Signing is not.
  On Windows, CI installs the installer silently after building it and checks that its manifest
  asks for no admin rights, that it registers for the current user only (HKCU) under
  `%LOCALAPPDATA%`, that the installed backend starts with the app's arguments without .NET or
  Node on the PATH, answers with the token and stops, that the installed app starts, that after
  "Try the demo instead" in its wizard the factory's window shows the UI ("Needs you", read through
  UI Automation by `desktop/scripts/window-check.ps1`), that the
  same installer run again while the app and its backend run closes both, replaces the files
  without leaving the earlier backend's behind and the app then starts again, and that the
  uninstaller removes it and, with `/DELETEAPPDATA`, the factory's folder
  (`desktop/scripts/smoke-windows.ps1`). The installer's look (icon, sidebar,
  header, copyright) is set in `tauri.conf.json` and `desktop/src-tauri/nsis/`; the bitmaps were
  compiled into an MUI2 test installer with makensis, not yet seen on Windows.

- **AC1's white one-click setup is built** (ADR-4dkg): the template's pages and `hooks.nsh` were
  compiled with makensis 3.09 into a setup with a stand-in app and backend and run under Wine 9
  on Ubuntu: welcome, the files (`/P`), finish and the uninstaller are white; not yet seen on
  Windows itself.
- **AC13 is built** (ADR-42kt): `tauri-plugin-updater` 2.14.1 behind the tray item and
  `dist/update.html`. Tested with the Rust tests (`update.rs`) and `node --test` (the release's
  configuration, manifest and notes). A release-style `.deb` was built on Ubuntu with a throw-away
  key: the CLI signed it and the app carries the updater's settings. Not yet tried end to end, from
  an installed release to the next one; the release job runs only on GitHub.
- **AC11 is built** (ADR-w4gg): a tag `v1.2.3` runs `build.yml` in full; the `desktop` job
  builds the installers with `npm run tauri -- build --config release.conf.json` (version `1.2.3`, from
  `desktop/scripts/release-version.mjs`), and the `release` job creates the GitHub release with
  them. A manual run on `main` with the input `release` does the same and creates the tag (ADR-jk8h). The tag check is tested with `node --test`; the workflow itself runs only on GitHub and is
  not yet tried with a real tag.

- **AC12 is built**: `desktop/dist/loading-game.js` draws the scene on a canvas in
  `desktop/dist/index.html`. Its rules (jump, landing, hits, auto play that clears every obstacle,
  a new run after a crash) are tested with `node --test` (`test/loading-game.test.mjs`); drawing
  was checked in Chromium (light, dark, a crash, a problem). The start page is not reachable from
  Reqnroll, so AC12 has no Gherkin scenario, as AC9.

### Building

`cd desktop && npm ci && npm run build` (needs the .NET SDK, Node and Rust; on Ubuntu the
WebKitGTK and AppIndicator development packages). Details in `docs/desktop-and-server.md`.

### Out of scope

- Installing updates without the user's say, and update channels (betas).
- macOS notarisation and Linux packages beyond what Tauri builds by default.

### Open questions

- Which code-signing certificate signs the installer.
