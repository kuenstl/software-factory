# 7. Deployment view

## Modes

| Mode | Connectors | Executor | Auth |
| --- | --- | --- | --- |
| `Demo` (default) | In-memory fakes seeded from `DemoData` | `FakeExecutor`, `TeamCityExecutor` (fake TeamCity, simulated agent) | Fixed dev user |
| `Production` | Real clients (`AddFactoryConnectors`) | Copilot SDK / TeamCity | Windows auth + AD group (milestone 9) |

`Production` still fails at startup with a message until Windows
authentication and the production secrets providers exist (milestone 9,
ADR-0003). The connectors themselves are wired and tested.

## Nodes

| Node | Runs |
| --- | --- |
| Customer Windows VM | `Factory.Web` (orchestrator, UI, scheduler), SQLite database and data folder, the local source mirror, `git` on `PATH`; the CopilotSdkExecutor runs in this process |
| TeamCity agent | The AI build configuration from `teamcity/` (Kotlin DSL) and its agent script; setup in [docs/teamcity.md](../../teamcity.md) |
| Developer laptop | Demo mode: `npm run build` in `ui/` once, then `dotnet run --project src/Factory.Web` |

## Continuous integration

`.github/workflows/build.yml` runs on every push and pull request: format
check, the full test suite with the coverage gate (QUAL-011), and the demo
repository's own tests (ADR-0024). A second job checks the Svelte UI: types,
Vitest, and Playwright against the backend in demo mode (ADR-0027).
