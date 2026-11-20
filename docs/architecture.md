# Architecture

Short on purpose; decisions and their alternatives are in [adr/](adr/).

## Building blocks and dependency rules

```
                 Factory.Web  (composition root, Blazor UI, endpoints, later: scheduler)
                 /     |     \          \
   Factory.Connectors  |  Factory.Executors  Factory.Persistence
                 \     |     /          /
                    Factory.Core  (domain model + ports)
```

- **Factory.Core** — entities (`Ticket`, `Refinement`, `Run`, `RunResult`,
  `ReviewFinding`, `AuditEntry`), ports (`Ports/`, `Execution/IExecutor`,
  `Audit/IAuditLog`) and the context bundle shape. No references.
- **Factory.Persistence** — `FactoryDbContext` (SQLite), migrations, `EfAuditLog`.
- **Factory.Connectors** — real clients (milestone 2) and the fakes in `Fakes/`.
- **Factory.Executors** — `FakeExecutor` now; Copilot SDK (milestone 4) and TeamCity (milestone 8) later.
- **Factory.Web** — wires everything in `Hosting/FactoryServiceCollectionExtensions.cs`.

Enforced by `tests/Factory.Tests/Architecture/ArchitectureTests.cs`:
Core references nothing; Connectors and Executors reference only Core;
**Executors never reference Connectors** (QUAL-001).

## Trust boundary

```
 Jira / Bitbucket / TeamCity  <── tokens ──  Orchestrator (Factory.Web)
                                               │  bundle + workspace only
                                               ▼
                                            Executor ── patch, report ──> Orchestrator
                                                                          (patch guard, verify, push)
```

The orchestrator is the only component with Jira, Bitbucket and TeamCity
tokens. Executors receive a context bundle and a workspace and return a
patch; they never push. Hidden scenarios never cross the boundary.

## Modes

| Mode | Connectors | Executor | Auth |
| --- | --- | --- | --- |
| `Demo` (default) | In-memory fakes seeded from `DemoData` | `FakeExecutor` | Fixed dev user |
| `Production` | Real clients (milestone 2) | Copilot SDK / TeamCity | Windows auth + AD group (milestone 9) |

`Production` currently fails at startup with a message (ADR-0003).

## Startup

1. Apply EF Core migrations to `<DataDirectory>/factory.db`.
2. Sync the configured Jira project's issues into `Ticket` snapshots; audit `tickets.sync`.
3. Serve the UI. Every page requires an authenticated user (fallback policy); `/healthz` is anonymous.
