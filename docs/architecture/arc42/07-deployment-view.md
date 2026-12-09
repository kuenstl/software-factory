# 7. Deployment view

## Modes

| Mode | Connectors | Executor | Auth |
| --- | --- | --- | --- |
| `Demo` (default) | In-memory fakes seeded from `DemoData` | `FakeExecutor`, `BuildAgentExecutor` (fake TeamCity, simulated agent) | Fixed dev user |
| `Production` | Real clients (`AddFactoryConnectors`), source mirror from Bitbucket or GitHub | Copilot SDK and/or Claude (ADR-0037); the build-agent executor on TeamCity or GitHub Actions once server hosting exists | The hosting's: desktop token now, Windows auth + AD group with REQ-018 |

`Production` (REQ-031, ADR-0033) starts only with `Factory:Hosting=Desktop`,
`Factory:Secrets=Protected` and the Copilot SDK or the Claude executor on, and without the
build-agent executor behind a desktop backend. Otherwise the start stops and names
every problem. A Jira that does not answer at start does not stop it: the health
page shows why the ticket sync failed.

## Hostings (ADR-0030)

`Factory:Hosting` is independent of the mode.

| Hosting | Listens on | Sign-in |
| --- | --- | --- |
| `Laptop` (default) | the configured URL (`launchSettings.json`: `http://localhost:5114`) | demo mode: fixed dev user for requests from this machine |
| `Desktop` | `http://127.0.0.1:<free port>`; `Host` must be `localhost` or `127.0.0.1` | `Authorization: Bearer <per-start token>` from `backend.json`, signed in as the account the backend runs as; one backend per user (`backend.lock`) |
| `Server` | not built yet (REQ-018); stops the start | Windows authentication + AD group |

## Nodes

| Node | Runs |
| --- | --- |
| Customer Windows VM | `Factory.Web` (orchestrator, UI, scheduler), SQLite database and data folder, the local source mirror, `git` on `PATH`; the CopilotSdkExecutor runs in this process |
| TeamCity agent | The AI build configuration from `teamcity/` (Kotlin DSL) and the agent script from `agent/`; setup in [docs/teamcity.md](../../teamcity.md) |
| GitHub Actions runner (instead, `Factory:BuildServer`) | Self-hosted, labelled `software-factory`; the workflow from `github-actions/` and the same agent script; setup in [docs/github-actions.md](../../github-actions.md) |
| Developer laptop | Demo mode: `npm run build` in `ui/` once, then `dotnet run --project src/Factory.Web` |

## Continuous integration

`.github/workflows/build.yml` runs on every push and pull request: format
check, the full test suite with the coverage gate (QUAL-011), and the demo
repository's own tests (ADR-0024). A second job checks the Svelte UI: types,
Vitest, and Playwright against the backend in demo mode (ADR-0027).
