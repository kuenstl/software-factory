# 7. Deployment view

## Modes

| Mode | Connectors | Executor | Auth |
| --- | --- | --- | --- |
| `Demo` (default) | In-memory fakes seeded from `DemoData` | `FakeExecutor`, `BuildAgentExecutor` (fake TeamCity, simulated agent) | Fixed dev user |
| `Production` | Real clients (`AddFactoryConnectors`), source mirror from Bitbucket or GitHub | Copilot SDK and/or Claude (ADR-0039); the build-agent executor on TeamCity or GitHub Actions once server hosting exists | The hosting's: the desktop token, or Windows authentication and the AD group on a server (REQ-018) |

`Production` (REQ-031, ADR-0033) starts only with `Factory:Hosting=Desktop` or `Server`,
`Factory:Secrets=Protected` and the Copilot SDK or the Claude executor on, and without the
build-agent executor behind a desktop backend. Otherwise the start stops and names
every problem. An issue tracker (Jira or GitHub Issues, ADR-0055) that does not answer at start does not stop it: the health
page shows why the ticket sync failed. The desktop app's first-run wizard (REQ-017 AC5,
ADR-0054) lists these needs before the start (`Factory.Web setup check`) and writes the
settings to `<DataDirectory>/settings.json`, which overrides the bundled `appsettings.json`
and is overridden by environment variables and arguments. The GitHub token comes from
the GitHub CLI's sign-in of the account the backend runs as, else from the store; a server
uses the store only (`Factory:GitHub:TokenSource=Store`, ADR-0056).

## Hostings (ADR-0030)

`Factory:Hosting` is independent of the mode.

| Hosting | Listens on | Sign-in |
| --- | --- | --- |
| `Laptop` (default) | the configured URL (`launchSettings.json`: `http://localhost:5114`) | demo mode: fixed dev user for requests from this machine |
| `Desktop` | `http://127.0.0.1:<free port>`; `Host` must be `localhost` or `127.0.0.1` | `Authorization: Bearer <per-start token>` from `backend.json`, signed in as the account the backend runs as; one backend per user (`backend.lock`) |
| `Server` | `https://*:<Factory:Server:Port>` (443) only, HTTP/1.1, certificate from `LocalMachine\My` by thumbprint; runs as a Windows Service (REQ-018, ADR-0037) | Windows authentication (Negotiate); only members of `Factory:Server:AllowedGroup`, others 403, anonymous 401 |

## Nodes

| Node | Runs |
| --- | --- |
| Customer Windows VM | `Factory.Web` (orchestrator, UI, scheduler), SQLite database and data folder, the local source mirror, `git` on `PATH`; the CopilotSdkExecutor runs in this process |
| TeamCity agent | The AI build configuration from `teamcity/` (Kotlin DSL) and the agent script from `agent/`; setup in [docs/teamcity.md](../../teamcity.md) |
| GitHub Actions runner (instead, `Factory:BuildServer`) | Self-hosted, labelled `software-factory`; the workflow from `github-actions/` and the same agent script; setup in [docs/github-actions.md](../../github-actions.md) |
| Team Windows Server | The `SoftwareFactory` service under a gMSA from `%ProgramFiles%\SoftwareFactory`, data, keys and `factory/` in `%ProgramData%\SoftwareFactory`; installed by `deploy/windows-server/install.ps1`, guide in [docs/setup-windows-server.md](../../setup-windows-server.md) |
| Developer PC (desktop app) | The Tauri app from `desktop/` and its sidecar backend (`Factory:Hosting=Desktop`), started detached as the user; state and data under the user's profile (ADR-0038) |
| Developer laptop | Demo mode: `npm run build` in `ui/` once, then `dotnet run --project src/Factory.Web` |

## Continuous integration

`.github/workflows/build.yml` runs on every pull request and on pushes to `main`, once
per commit, and a newer commit cancels the older run (ADR-0042): format check, the full test suite with the coverage gate (QUAL-011), and the demo
repository's own tests (ADR-0024). A second job checks the Svelte UI: types,
Vitest, and Playwright against the backend in demo mode (ADR-0027). A third job builds the
desktop app on Windows and Ubuntu: the sidecar, `cargo fmt`, `clippy`, `cargo test` and the
installers, kept as artifacts (ADR-0038). A tag `vMAJOR.MINOR.PATCH` builds everything with
that version and publishes the installers as the tag's GitHub release (ADR-w4gg); so does a manual run on `main` with the version as its input,
which creates the tag (ADR-jk8h). A release's installers are signed for the updater, and the
release carries `latest.json`, from which installed desktop apps update themselves when the user
agrees (ADR-42kt). The release stays a draft until `latest.json` is up too, and an update waits
for the backend's process to end before it installs (ADR-f6rb).
