# Desktop app, simple setup and Windows Server hosting

What it takes to install the factory on a developer PC with one installer, give it
a real web UI in a Tauri desktop app with the C# backend doing the agentic work in
the background, and keep hosting the same thing on a Windows Server. Decisions:
[ADR-0019](adr/0019-spa-ui-over-a-json-api.md),
[ADR-0020](adr/0020-desktop-app-with-tauri-and-a-backend-sidecar.md),
[ADR-0021](adr/0021-hosting-on-windows-server.md),
[ADR-0022](adr/0022-svelte-ui-under-ui-during-the-migration.md),
[ADR-0028](adr/0028-svelte-ui-at-the-root-without-blazor.md). Requirements:
[REQ-017](requirements/functional/REQ-017-desktop-app-and-installer.md),
[REQ-018](requirements/functional/REQ-018-server-hosting.md),
[REQ-019](requirements/functional/REQ-019-web-api.md),
[REQ-020](requirements/functional/REQ-020-web-ui.md).

## Target picture

```
 Dev PC (per user)                          Windows Server (team)
 ┌──────────────────────────────┐           ┌──────────────────────────────────┐
 │ Tauri app (desktop/)         │           │ Windows Service (gMSA)           │
 │  webview: Svelte UI (ui/)    │──or URL──▶│  Factory backend, HTTPS          │
 │        │ token + /api        │           │  Windows auth + AD group         │
 │        ▼                     │           │  serves Svelte UI + /api         │
 │ backend sidecar (Factory.Web)│           └──────────────────────────────────┘
 │  127.0.0.1:<port>, per user  │                  ▲ browser (team)
 │  night scheduler, executors  │
 └──────────────────────────────┘
```

One backend (`src/Factory.Web`), two hostings (`Factory:Hosting=Desktop|Server`),
one UI (`ui/`), orthogonal to `Factory:Mode=Demo|…`.

## Gap analysis

| Area | Before | Needed |
| --- | --- | --- |
| Decisions | ADR-0006 Blazor Server; brief: laptop only, no login | ADR-0019..0021 (done) |
| Backend API | none: pages inject services and the database | JSON API under `/api` (done, REQ-019); live updates as Server-Sent Events (done, REQ-030, ADR-0032) |
| UI | Blazor pages with logic inline | SvelteKit SPA in `ui/`, served at `/` (done; Blazor removed, ADR-0028) |
| Hosting | Kestrel on localhost, demo sign-in | Desktop: loopback, per-start token, Host check, no CORS (done, ADR-0030). Server: Windows Service, HTTPS, Negotiate + AD group (done, REQ-018, ADR-0037) |
| Real mode | `Factory:Mode` other than Demo throws (milestone 9) | Protected secret store (done, ADR-0030); `Factory:Mode=Production` on the desktop backend (done, REQ-031, ADR-0033) |
| Packaging | `dotnet run` | self-contained single-file backend, Tauri app with sidecar, NSIS installer; server install script |
| Tests | acceptance steps read HTML | steps read the API (done); Vitest and Playwright for `ui/` (both running) |

## Phases

1. **API next to Blazor (done).** `Factory.Web/Api/*`: one file per area, records in
   `ApiContracts.cs`, sign-in on every endpoint, `X-Factory-Request` on writes,
   problem details for refusals. The queries live in `TicketQueries` and
   `RunQueries`. Live updates (done, REQ-030, ADR-0032): `/api/events` names the areas
   every database save changed, and the UI reads them again. Next: an OpenAPI document and
   generated TypeScript types.
2. **Svelte UI (done, REQ-020).** `ui/` with SvelteKit 3, TypeScript and
   `adapter-static` (SPA fallback). Routes: `/`, `/refinement`, `/refinement/[key]`,
   `/runs`, `/implementation`, `/review`, `/metrics` (with the station times; `/stations` redirects there), `/health`, `/audit`.
   The layout imports `ui/src/styles/app.css` (tokens, fonts, `DESIGN.md`). Text from
   tickets, PRs and diffs as text only. `npm run build` writes into `wwwroot/ui`;
   `dotnet build -p:BuildUi=true` runs it first. The backend serves it
   (`Hosting/WebUi.cs`); until phase 6 that was under `/ui/` next to the Blazor pages
   (ADR-0022). The review board has a review-first diff view (REQ-026, ADR-0026).
   Playwright drives the built UI in Chromium against the backend in demo mode
   (`npm run e2e`, `ui/e2e/`, ADR-0027): every page, and a demo day from refinement
   to posted review findings; CI runs it in the `ui` job.
3. **Hostings.** Desktop and Server as in ADR-0020 and ADR-0021, plus the
   milestone 9 secrets providers and real mode. *Desktop hosting is done*
   (`Factory:Hosting=Desktop`, `Hosting/Desktop/`, ADR-0030). It takes a lock per
   user, binds `127.0.0.1:0`, writes `backend.json` (url, token, process id) to the
   user's state folder, allows only loopback `Host` names, and signs a request in
   only with the bearer token. The UI takes the token from `#token=` and has no CORS.
   *The protected secret store is done* (`Factory:Secrets=Protected`, Data Protection,
   DPAPI on Windows, `Factory.Web secrets set <name>`). *Real mode is done*
   (`Factory:Mode=Production`, REQ-031, ADR-0033): the real connectors, the secret
   store without a demo wrapper and the Copilot agent. It starts only on a desktop
   backend or a server, with the protected store and the Copilot executor. A Jira that does not
   answer leaves the start running, and the health page shows why. *Server hosting is done*
   (`Factory:Hosting=Server`, `Hosting/Server/`, REQ-018, ADR-0037): a Windows Service on one
   HTTPS endpoint, Negotiate with the AD group as a role, the secret store's keys with DPAPI-NG,
   and `deploy/windows-server/install.ps1` and `uninstall.ps1` (guide:
   [setup-windows-server.md](setup-windows-server.md)); it still has to be tried on a Windows
   Server in a domain. Still open: the build-agent executor (TeamCity or GitHub Actions) in
   real mode on a server.
4. **Tauri app (done, ADR-0038).** `desktop/src-tauri` (Tauri 2.13): the backend is the
   sidecar `factory-backend`, published self-contained and single-file by
   `desktop/scripts/build-backend.mjs`, with its files as resources. The app starts it
   detached when `/healthz` does not answer, opens the UI with the token of this start, and
   keeps a tray with "Open", "Stop backend" and "Quit"; closing the window asks "Hide" or
   "Quit" (ADR-0065); `desktop.json` with `serverUrl` shows a team server instead. See "Building the desktop app" below.
5. **Setup.** NSIS per-user installer (Windows) and .deb and AppImage (Ubuntu) from
   `npm run build` in `desktop/` (done with phase 4); first-run wizard (git, mode, tokens, night window, logon task via `schtasks`);
   `deploy/windows-server/install.ps1` and `uninstall.ps1` and `docs/setup-windows-server.md`
   (done with phase 3); `docs/setup-dev-pc.md`.
6. **Remove Blazor (done, ADR-0028).** The Razor components, bUnit and the static web
   assets are gone; the backend serves the UI at `/` (base path `''`, no `PORTED_PAGES`), the
   stylesheet and fonts live in `ui/src/styles`, and every acceptance step reads the API.

## Building the desktop app (REQ-017, ADR-0038)

Needs the .NET SDK, Node 22 and Rust (stable); on Ubuntu also
`libwebkit2gtk-4.1-dev libayatana-appindicator3-dev librsvg2-dev libxdo-dev libssl-dev`.

```bash
cd desktop
npm ci
npm run build            # backend as sidecar, then the installers
cd src-tauri && cargo test
```

The installers are in `desktop/src-tauri/target/release/bundle/`: `nsis/*-setup.exe` on
Windows (per user, no admin rights), `deb/*.deb` and `appimage/*.AppImage` on Ubuntu. CI
builds them on both systems (job `desktop`). On Windows it then installs the installer silently,
runs the installed backend and app, installs it again over the running app, which then starts again, and uninstalls it with its data (`scripts/smoke-windows.ps1`); on a
Windows PC without the app installed, the same check is
`pwsh desktop/scripts/smoke-windows.ps1 -Installer <the setup.exe>`.

The Windows installer is a white one-click setup (ADR-4dkg): welcome with "Install", the files,
finish with "Open Software Factory now". It lives in `desktop/src-tauri/nsis/`: `installer.nsi`
(Tauri's NSIS template with the pages cut down; the changes are marked `SOFTWARE FACTORY`),
`hooks.nsh` (the look: white pages, the font, the texts; and closing the app and the backend
before files are replaced), `sidebar.bmp` (welcome and finish pages, 164×314) and `header.bmp`
(the files page, 150×57). The bitmaps are drawn from the mark and the Geist font; after changing
the look, run `node scripts/installer-art.mjs` in `desktop/` (it needs `npm ci` in `ui/` for
Playwright) and commit the BMP files. After upgrading `@tauri-apps/cli`, copy the bundler's new
`installer.nsi` and redo the marked changes.

| | Windows | Ubuntu |
| --- | --- | --- |
| State (`backend.json`, `backend.log`, `desktop.json`) | `%LOCALAPPDATA%\SoftwareFactory` | `~/.local/state/software-factory` |
| Data (database, secrets, runs, your `factory/`) | `%LOCALAPPDATA%\SoftwareFactory\data` | `~/.local/share/software-factory` |

To use a team server (REQ-018) instead of a backend on this PC, write
`{ "serverUrl": "https://factory.example.com" }` into `desktop.json` and open the app again.
On GNOME the tray icon needs the AppIndicator extension.

Closing the window asks (REQ-017 AC9, ADR-0065):

- **Hide** hides the window; the app stays in the tray (Windows: the notification area) and the
  backend keeps running, so the night's runs go on. Start the app again to open the window; that
  also works on GNOME without a tray icon.
- **Quit** stops the backend and exits the app, as the tray's "Quit" does. With a team server it
  only exits the app.
- **Cancel** keeps the window open.

The first-run wizard's window closes without asking.

### Releasing (REQ-017 AC11, ADR-w4gg, ADR-jk8h)

Without git, from any browser, a phone's included: open the repository's **Actions** tab, choose
the **Build** workflow, then **Run workflow**, keep the branch `main`, enter the version, such as
`v0.2.0`, under "Publish a release", and start it (ADR-jk8h). The run creates the tag on the commit
it built. With git, tag the commit on `main` with the version and push the tag instead:

```bash
git tag v0.2.0
```

```bash
git push origin v0.2.0
```

Either way the `Build` workflow runs in full, builds the installers as version `0.2.0`, and,
once every job passed, creates the release `v0.2.0` on the repository's Releases page with
`Software.Factory_0.2.0_x64-setup.exe`, the `.deb` and the `.AppImage`, and notes generated
from the merged pull requests. Tags take the form `vMAJOR.MINOR.PATCH` only; any other `v…` tag
fails the build. The release stays a draft until every file, `latest.json` included, is up
(ADR-f6rb). To redo a failed release, run the failed jobs again: the run replaces the draft it
left. A release that is published already is never replaced; delete it and the tag on GitHub
first. Do not make the tag on GitHub's "Draft a new release" page: that
publishes a release without installers, and the run then fails because the release exists.
The installers are not code-signed yet, so Windows SmartScreen asks before the first start.

### Updates (REQ-017 AC13, ADR-42kt)

An app installed from a release looks for a newer release a little after it starts and every six
hours. When there is one, a small window shows what is new, with **Update and restart** and
**Later**; the tray then offers "Update to x.y.z…" (otherwise "Check for updates…"). Updating stops
the backend for a moment (a run going on stops with it), installs the new version and opens the
factory again. Nothing is installed without that click. On Windows the setup shows only its
progress; on Ubuntu the .deb asks for your password, as installing it does, and the AppImage
replaces itself.

Updates are signed: the app installs only what was signed with the key whose public half it was
built with. Set the key up once, before the first release with updates (a release without it
fails, as its apps could never update):

```bash
cd desktop && npx tauri signer generate -w ~/.tauri/software-factory.key
```

Then, on GitHub, under the repository's **Settings → Secrets and variables → Actions**:

- the secret `TAURI_SIGNING_PRIVATE_KEY`: the contents of `~/.tauri/software-factory.key`;
- the secret `TAURI_SIGNING_PRIVATE_KEY_PASSWORD`: its password, if you gave one;
- the variable (not secret) `TAURI_UPDATER_PUBKEY`: the contents of `~/.tauri/software-factory.key.pub`.

Keep the private key somewhere safe besides GitHub: without it no release can update the apps
already installed, and everyone must install the next version by hand. A release then also
carries `latest.json`, which the apps read. Apps installed from releases before updates existed
(0.2.x) do not update themselves; install the first release with updates by hand. Local and pull
request builds never look for updates.

## Starting real mode (REQ-031)

### With the desktop app's wizard (REQ-017 AC5, ADR-0054)

The app shows its first-run wizard on its first start (an install that already has a factory
database goes on as before), and again from the tray's **Set up…**. It has three steps
(ADR-0059) and asks for addresses as a browser shows them, never for an API endpoint:

1. **Where is your code?** One repository address, e.g. `https://github.com/kuenstl/software-factory`
   (GitHub, GitHub Enterprise Server: any other host with `owner/repo`) or a Bitbucket Data Center
   clone address (`https://HOST/scm/PROJECT/repo.git`). The backend works out the API address, the
   git address, owner and name. With GitHub the tickets are the repository's issues and the builds
   are GitHub Actions; with Bitbucket they are Jira and TeamCity. "Try the demo instead" skips real mode.
   Git is checked silently and only mentioned when it is missing.
2. **Which agent?** The wizard finds the Copilot CLI and the Claude CLI on this machine and uses
   the login each already holds, so it asks for no key: for Copilot it saves the CLI's path as
   `Factory:Executors:CopilotSdk:CliPath` (the SDK shipped with the app drives that CLI); for
   Claude it sets `Factory:Executors:Claude:Runtime=Cli` (ADR-0060). "Claude with an Anthropic API
   key" stays as the third choice. Bitbucket asks here for the Jira and TeamCity addresses and the
   Jira project key; with GitHub, "Use other systems" offers them too.
3. **Tokens, then start.** One password field per token the choices need (`github-token`, or
   `bitbucket-token`, `jira-token`, `teamcity-token`; `anthropic-api-key` only for the API-key
   Claude). They go to the protected store, never into a file or onto a command line. One
   `github-token` serves GitHub Issues, the repository and Actions.
   If you are signed in with the GitHub CLI (`gh auth login`), you can leave `github-token`
   empty: the backend asks `gh auth token` for it (ADR-0056).

That last step also lists what real mode still needs, the same list the backend would refuse to
start with, and offers "Start in real mode" once nothing is missing. It warns about settings an
environment variable or argument sets over the wizard's (e.g. `Factory__Mode`). The mode is
saved only after the running backend has stopped. The settings land in
`settings.json` in the data folder (`%LOCALAPPDATA%\SoftwareFactory\data` or
`~/.local/share/software-factory`). It overrides the bundled `appsettings.json`, and
environment variables and arguments override it in turn.

The same check works from a terminal, with the arguments the app gives the backend:

```bash
dotnet run --project src/Factory.Web -- setup check --Factory:Hosting=Desktop --Factory:Secrets=Protected
```

### By hand

With GitHub (issues, repository or Actions), sign in with the GitHub CLI first and skip
`github-token`: by default (`"GitHub": { "TokenSource": "GhCli" }`) the backend takes the token
from `gh auth token --hostname <host>` and falls back to a stored `github-token`. Set
`"TokenSource": "Store"` to use only the stored token (a server does, ADR-0056). Where the token
came from shows on the health page, never the token. The `gh` token usually has wider scopes
than a fine-grained token (RISK-013).

Store the tokens first. Each value is read from standard input, never from an argument:

```bash
dotnet run --project src/Factory.Web -- secrets set jira-token
dotnet run --project src/Factory.Web -- secrets set bitbucket-token
dotnet run --project src/Factory.Web -- secrets set teamcity-token
dotnet run --project src/Factory.Web -- secrets set copilot-token
```

Then start the desktop backend in real mode, with the base URLs (HTTPS only) and the
project in `settings.json` in the data folder (`setup save` writes it), `appsettings.json` next to the backend, environment variables (`Factory__Mode`) or command-line arguments (`--Factory:Mode=Production`):

```json
{
  "Factory": {
    "Mode": "Production",
    "Hosting": "Desktop",
    "Secrets": "Protected",
    "JiraProjectKey": "ACME",
    "Repository": { "Owner": "ACME", "Name": "thermostat" },
    "Jira": { "BaseUrl": "https://jira.example.com" },
    "Bitbucket": { "BaseUrl": "https://bitbucket.example.com" },
    "TeamCity": { "BaseUrl": "https://teamcity.example.com" },
    "Executors": { "CopilotSdk": { "Enabled": true } }
  }
}
```

A setup that would half work stops the start, naming every problem: laptop hosting,
environment secrets, neither the Copilot nor the Claude executor (`"Claude": { "Enabled": true }` works in place of Copilot, ADR-0039), or the build-agent executor on a desktop backend
(ADR-0033). The health page shows whether the tickets were synced from Jira at start,
and if not, why. While the backend runs it syncs them again every minute (`Factory:TicketSyncInterval`,
ADR-0079), so a new issue shows up without a restart.

### A customised Jira project (REQ-jby9, ADR-gcr8)

Most Jira DC projects have their own issue types, required fields and workflow. Tell the factory
under `Factory:Jira`, then open the health page: its Jira check reads the project's create metadata
and names every issue type that is missing, every required field nothing fills and every configured
field that is not on the create screen, before anyone approves a spec.

```json
"Jira": {
  "BaseUrl": "https://jira.example.com",
  "Jql": "statusCategory != Done AND issuetype not in (Epic)",
  "FeatureIssueTypes": [ "Story", "Bug", "Task" ],
  "SubTaskIssueType": "Unteraufgabe",
  "AcceptanceCriteriaField": "customfield_10200",
  "EpicLinkField": "customfield_10101",
  "FeatureFields": { "components": "[{\"name\":\"Thermostat\"}]", "customfield_10300": "{\"value\":\"Heating\"}" },
  "SubTaskFields": { "components": "[{\"name\":\"Thermostat\"}]" },
  "Workflow": { "SpecApproved": "Selected for Development", "RunStarted": "In Progress", "PullRequestOpened": "In Review" }
}
```

- `Jql` narrows the ticket sync to the issues the team works on (no `ORDER BY`); without it the
  whole project is synced. Sub-tasks are left out by Jira's own flag, whatever the type is called.
- `FeatureIssueTypes` are offered in a new feature's draft, the first by default; the chosen type
  decides the run type (`factory/run-types.yaml`). `EpicIssueType` (default `Epic`) and
  `EpicNameField` let a new feature be an epic; with `EpicLinkField` a new feature joins the first
  epic named in its refinement context.
- `FeatureFields` and `SubTaskFields` are field id → the value as the JSON Jira's REST API takes,
  written into the issues the factory creates. A value that is not JSON stops the start.
- `Workflow` names the status a ticket moves to when its spec is approved, a run that changes code
  starts, and a run opens its pull request. A step without a status moves nothing; a move that fails
  is audited as failed and never stops the work.

## Prerequisites on a dev PC, by role

| Role | Needs |
| --- | --- |
| User of the desktop app | git; WebView2 (part of Windows 11) |
| Contributor | .NET 10 SDK, Node LTS, git; Rust and the Tauri prerequisites only to build the desktop app |
| Server admin | Windows Server 2022+, a gMSA, a TLS certificate, an AD group |

## Risks

- The local API is reachable by every process of the same user (token file) and,
  without the Host check and token, by web pages through DNS rebinding: ADR-0020.
- On a server, agent code runs as the service account: RISK-001 and RISK-004 weigh
  more, because several users' data and tokens are on one machine.
