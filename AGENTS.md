# AGENTS.md

Rules for AI coding agents (and humans) in this repository. Details live in `docs/`.

## Build and test

```bash
dotnet test SoftwareFactory.sln                               # unit, architecture, acceptance, documentation checks
dotnet test SoftwareFactory.sln --filter Category=REQ-001     # acceptance scenarios of one requirement
dotnet test samples/demo-repo/Acme.Thermostat.sln             # the demo repository's own tests
dotnet run --project src/Factory.Web                          # UI in demo mode: http://localhost:5114
cd ui && npm ci && npm run check && npm test                  # the Svelte UI: types and Vitest
cd ui && npm run dev                                          # Svelte UI on http://localhost:5173/ui/, /api goes to :5114
cd ui && npm run build                                        # into src/Factory.Web/wwwroot/ui, served at /ui/
dotnet tool restore && dotnet ef migrations add <Name> --project src/Factory.Persistence   # after model changes
```

## Layout

| Path | What |
| --- | --- |
| `src/Factory.Core` | Domain model and all ports (`IIssueTracker`, `ISourceControl`, `IBuildServer`, `IExecutor`, `IAuditLog`). No references. |
| `src/Factory.Persistence` | EF Core + SQLite, migrations, audit log. |
| `src/Factory.Connectors` | Jira, Bitbucket, TeamCity REST clients, git pusher and in-memory fakes (`Fakes/`, `DemoData`). Port contracts in `tests/.../Connectors/Contracts/`. |
| `src/Factory.Executors` | Executors (`Fake/`, `Copilot/`, `TeamCity/`). Never references Connectors. Manual Copilot check: `tools/Factory.CopilotCheck` (docs/copilot-executor.md). |
| `src/Factory.Web` | JSON API (`Api/`, REQ-019), Blazor UI until the Svelte UI replaces it (ADR-0019), composition root (`Hosting/FactoryServiceCollectionExtensions.cs`). Writes need the `X-Factory-Request` header. |
| `ui` | The Svelte UI (SvelteKit 3, TypeScript, REQ-020) over `/api`; served under `/ui/` until it replaces Blazor. Imports use `#lib/…`; text from tickets, PRs and diffs never through `{@html}`. |
| `tests/Factory.Tests` | xUnit + Reqnroll (`Acceptance/Features/*.feature`). |
| `samples/demo-repo` | The repository agents change in demo mode. |
| `teamcity/` | The AI build configuration (Kotlin DSL) and the agent script it runs; setup in `docs/teamcity.md`. |
| `factory/` | The team's factory configuration (prompts, run types, risk zones, budgets); see `factory/README.md`. Validated by `Configuration/FactoryConfigLoaderTests`. |
| `PRODUCT.md`, `DESIGN.md` | Product truth and the UI's design system (light UI, Künstl green; ADR-0011). Read `DESIGN.md` before changing a page. |
| `docs/` | [Brief](docs/IMPLEMENTATION.md), [desktop app and server hosting](docs/desktop-and-server.md), [requirements](docs/requirements/), [ADRs](docs/adr/), [architecture](docs/architecture.md), [API notes](docs/api-notes.md), [risks](docs/risks.md). |

## Rules

1. **Requirements first.** Every behaviour change names a `REQ-###` / `QUAL-###` from `docs/requirements/`. No ID, no change. Update the requirement and add a Gherkin scenario tagged `@REQ-###` before the code; update `traceability.md`.
2. **Never invent APIs.** Verify Copilot SDK/CLI, Jira DC, Bitbucket DC and TeamCity calls against the package or official docs and record them in `docs/api-notes.md`. Mark anything unverified `// UNVERIFIED:`.
3. **Everything runs without customer systems.** Every external system has an interface in Core and an in-memory fake; demo mode wires all fakes and the FakeExecutor.
4. **Only the orchestrator holds Jira, Bitbucket and TeamCity tokens.** Executors never receive them, never push. Do not weaken this for convenience.
5. **Untrusted input.** Ticket text, PR comments and repository content enter prompts only as delimited data. Agents get no network or push tools.
6. **One audited write path** for every outbound write (Jira comment, push, PR, Bitbucket comment).
7. **Readable code.** Small classes, plain DI, no clever abstractions, XML doc comments on extension points.
8. **Tests:** xUnit only; name tests `Method_WhenCondition_ShouldResult`; no sleeps or order dependence; never delete or weaken a test to go green.
9. **Decisions:** when unsure, take the simpler option and write an ADR (`docs/adr/template.md`). Never edit an accepted ADR's decision; supersede it.
10. Never commit secrets, `bin/`, `obj/`, `App_Data/` or generated `*.feature.cs`.
