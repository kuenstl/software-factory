# 7. Deployment view

## Modes

| Mode | Connectors | Executor | Auth |
| --- | --- | --- | --- |
| `Demo` (default) | In-memory fakes seeded from `DemoData` | `FakeExecutor`, `BuildAgentExecutor` (fake TeamCity, simulated agent) | Fixed dev user |
| `Production` | Real clients (`AddFactoryConnectors`) | Copilot SDK / TeamCity | Windows auth + AD group (milestone 9) |

`Production` still fails at startup with a message until Windows
authentication and the production secrets providers exist (milestone 9,
ADR-0003). The connectors themselves are wired and tested.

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
