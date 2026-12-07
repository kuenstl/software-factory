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
  `Audit/IAuditLog`, `Secrets/`, `Configuration/IConfigVersionSource`), the
  factory configuration (`Configuration/`) and context bundles (`Bundles/`).
  No project references; YamlDotNet is its only package (ADR-0008).
- **Factory.Persistence** — `FactoryDbContext` (SQLite), migrations, `EfAuditLog`.
- **Factory.Connectors** — real clients (`Jira/`, `Bitbucket/`, `TeamCity/`, shared `Http/`) and the fakes in `Fakes/` (ADR-0007).
- **Factory.Executors** — `FakeExecutor`, `CopilotSdkExecutor` (with `ToolPolicy`; ADR-0010), `TeamCityExecutor` (Copilot CLI on a TeamCity agent; ADR-0015, `teamcity/`, docs/teamcity.md). `tools/Factory.CopilotCheck` is the manual check. `TaskLoop/TaskLoopRunner` runs a task loop run type on an executor (ADR-0026).
- **Factory.Web** — wires everything in `Hosting/FactoryServiceCollectionExtensions.cs`. The UI follows `DESIGN.md` (ADR-0009).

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

The TeamCityExecutor runs inside the orchestrator; across the boundary, the
TeamCity build gets only a one-time bundle link and the Copilot token (as a
password parameter), and returns its result as artifacts.

## Task loop

A run type with `taskLoop` (REQ-026, ADR-0026) replaces the single executor call
by the loop of the Superpowers skills, with the orchestrator as the controller:

```
 planner session ──> tasks 1..n
 for each task:  executor session (task bundle, checkout = loop repo head)
                   └─> commit to loop repo ──> task reviewer session (diff, brief, spec)
                   └─> findings open? fix round: fresh executor session with the findings, re-review
 loop repo diff against the base commit ──> patch guard, verification, PR, risk-based review
```

The loop repository is a local clone of the source mirror; no session pushes or
holds a token. Planner and reviewer have no tools. Supported on `fake` and
`copilot-sdk`, which clone from `WorkspaceInfo.SourceRepository`.

## Modes

| Mode | Connectors | Executor | Auth |
| --- | --- | --- | --- |
| `Demo` (default) | In-memory fakes seeded from `DemoData` | `FakeExecutor`, `TeamCityExecutor` (fake TeamCity, simulated agent) | Fixed dev user |
| `Production` | Real clients (`AddFactoryConnectors`), Bitbucket source mirror | Copilot SDK, TeamCity | Windows authentication (Negotiate) + AD group, HTTPS only, secrets from `ProtectedFile` or `Vault` (ADR-0017, docs/deploy-windows.md) |

`Production` starts only fully configured: it names the missing or unsafe
setting otherwise (REQ-008 AC7). Deployment: `docs/deploy-windows.md`.

## Connector configuration

| Key | Meaning |
| --- | --- |
| `Factory:Jira:BaseUrl` | e.g. `https://jira.example.com` (HTTPS only, context path allowed) |
| `Factory:Jira:TokenSecret` | secret name, default `jira-token` |
| `Factory:Jira:SubTaskIssueType` | default `Sub-task` |
| `Factory:Jira:AcceptanceCriteriaField` | custom field id holding acceptance criteria, e.g. `customfield_10200` (optional) |
| `Factory:Bitbucket:BaseUrl` / `TokenSecret` | default secret `bitbucket-token`; pushes go to `{BaseUrl}/scm/{project}/{repo}.git` |
| `Factory:Bitbucket:CommitterName` / `CommitterEmail` | identity of the pushed commits |
| `Factory:TeamCity:BaseUrl` / `TokenSecret` | default secret `teamcity-token` |

In development, secrets come from environment variables
`FACTORY_SECRET_<NAME>` (e.g. `FACTORY_SECRET_JIRA_TOKEN`). Tokens are never
put in `appsettings.json`. The orchestrator needs `git` on its `PATH`.

## Factory configuration and bundles

```
factory/ ──FactoryConfigLoader──> FactoryConfig ─┐            (read for every bundle)
                                                 ├─BundleStore.Create─> bundles/run-<id>/ + .zip + .zip.sha256
Ticket + approved spec + impact files ───────────┘   (build in staging, validate, store)
                                     hidden scenarios ──> only to the validator
```

`Factory:ConfigDirectory` names the folder (default `../../factory` from the
content root). The health page shows its commit and validation result.

## Startup

1. Apply EF Core migrations to `<DataDirectory>/factory.db`.
2. Sync the configured Jira project's issues into `Ticket` snapshots; audit `tickets.sync`.
3. Serve the UI. Every page requires an authenticated user (fallback policy); `/healthz` is anonymous.
