# AGENTS.md

Rules for AI coding agents (and humans) in this repository. Details live in `docs/`.

## Build and test

```bash
dotnet test SoftwareFactory.slnx                               # unit, architecture, acceptance, documentation checks
dotnet test SoftwareFactory.slnx -p:CollectCoverage=true       # the same plus the coverage gate (QUAL-011), as CI runs it
dotnet test SoftwareFactory.slnx --filter Category=REQ-001     # acceptance scenarios of one requirement
dotnet test samples/demo-repo/Acme.Thermostat.sln             # the demo repository's own tests
dotnet tool restore && cd tests/Factory.Tests && dotnet stryker   # mutation testing of Factory.Core's checks (QUAL-013; slow, CI runs it weekly)
dotnet run --project src/Factory.Web                          # demo mode: http://localhost:5114 (build ui/ first)
dotnet run --project src/Factory.Web -- --Factory:Hosting=Desktop   # desktop backend: free loopback port, address and token in backend.json (ADR-0030)
dotnet run --project src/Factory.Web -- secrets set jira-token 2027-03-01  # store a token from stdin (Factory:Secrets=Protected), with its last valid day (ADR-0078)
dotnet run --project src/Factory.Web -- setup check                 # what real mode still needs on this machine (REQ-031 AC6)
cd ui && npm ci && npm run check && npm test                  # the Svelte UI: types and Vitest
cd ui && npm run e2e                                          # build the UI, Playwright against demo mode on :5199 (ADR-0027)
cd ui && npm run dev                                          # Svelte UI on http://localhost:5173/, /api goes to :5114
cd ui && npm run build                                        # into src/Factory.Web/wwwroot/ui, served at /
cd desktop && npm ci && npm run build                         # desktop app: backend as sidecar, then the installers (ADR-0038)
cd desktop/src-tauri && cargo test                            # the desktop app's Rust tests (after the backend step)
node tools/docs/docs.mjs generate                             # ADR and requirement indexes into docs/generated/, not committed (ADR-0071); `new adr "Title"`, `new req "Title"` give a random ID such as ADR-k7q2 (ADR-4gnq), never number one by hand; `renumber` if `check` complains
dotnet tool restore && dotnet ef migrations add <Name> --project src/Factory.Persistence   # after model changes
```

## Layout

| Path | What |
| --- | --- |
| `src/Factory.Core` | Domain model and all ports (`IIssueTracker`, `ISourceControl`, `IBuildServer`, `IGitHubIssues`, `IExecutor`, `IAuditLog`). No references. |
| `src/Factory.Persistence` | EF Core + SQLite, migrations, audit log. |
| `src/Factory.Connectors` | Jira or GitHub Issues (`Factory:IssueTracker`, ADR-0055), Bitbucket or GitHub (`Factory:SourceControl`), TeamCity or GitHub Actions (`Factory:BuildServer`, ADR-0034, ADR-0035) REST clients, git pusher and mirror (`Git/`) and in-memory fakes (`Fakes/`, `DemoData`). Port contracts in `tests/.../Connectors/Contracts/`. |
| `src/Factory.Executors` | Executors (`Fake/`, `Copilot/`, `BuildAgent/` for TeamCity or GitHub Actions). Never references Connectors. Manual Copilot check: `tools/Factory.CopilotCheck` (docs/copilot-executor.md). |
| `src/Factory.Web` | JSON API (`Api/`, REQ-019), serves the built UI at `/` (`Hosting/WebUi.cs`, ADR-0028), no pages of its own; composition root (`Hosting/FactoryServiceCollectionExtensions.cs` and one partial file per part, ADR-0062). Writes need the `X-Factory-Request` header. |
| `ui` | The factory's only UI (SvelteKit 3, TypeScript, REQ-020) over `/api`; styles and fonts in `src/styles`. Imports use `#lib/…`; text from tickets, PRs and diffs never through `{@html}`. |
| `tests/Factory.Tests` | xUnit + Reqnroll (`Acceptance/Features/*.feature`). |
| `desktop/` | The Tauri desktop app (REQ-017, ADR-0038): `src-tauri/` (Rust), the start page and the first-run wizard in `dist/` (`setup.html`, ADR-0054), `scripts/build-backend.mjs` (backend as sidecar). Installers for Windows (NSIS, signed through SignPath on a manual run of main: `signpath/`, `docs/code-signing.md`, ADR-pp6r) and Ubuntu (.deb, AppImage). |
| `samples/demo-repo` | The repository agents change in demo mode; its Reqnroll step definitions for the hidden scenarios in `tests/Acme.Thermostat.Tests/Steps/` (ADR-0085, [setup for your repository](docs/reqnroll-scenarios.md)). |
| `agent/` | The agent script the build-agent executor runs on TeamCity and GitHub Actions (`factory-ai-run.sh`). |
| `teamcity/` | The TeamCity AI build configuration (Kotlin DSL); setup in `docs/teamcity.md`. |
| `github-actions/` | The GitHub Actions AI workflow to copy into the product repository; setup in `docs/github-actions.md` (REQ-033). |
| `tools/jira-sandbox/` | A local Jira on the Atlassian Plugin SDK, an HTTPS proxy, a seed script and the recorder of the Jira test responses (`record.mjs`), to try the Jira connector on a real server; guide in `docs/jira-sandbox.md` (ADR-jch7). |
| `tools/bitbucket-sandbox/`, `tools/teamcity-sandbox/` | The same for Bitbucket DC (SDK) and TeamCity (server and agent); guides in `docs/bitbucket-sandbox.md`, `docs/teamcity-sandbox.md` (ADR-92wy). |
| `deploy/windows-server/` | `install.ps1` and `uninstall.ps1` of server hosting (REQ-018, ADR-0037); guide in `docs/setup-windows-server.md`. Server hosting code: `src/Factory.Web/Hosting/Server/`. |
| `.github/workflows/` | CI: format check, tests with the coverage gate, demo repository tests (ADR-0024); weekly mutation testing (`mutation.yml`, QUAL-013). |
| `factory/` | The team's factory configuration (prompts, run types, risk zones, budgets); see `factory/README.md`. Validated by `Configuration/FactoryConfigLoaderTests`. |
| `PRODUCT.md`, `DESIGN.md` | Product truth and the UI's design system (light UI, Künstl green; ADR-0011). Read `DESIGN.md` before changing a page. |
| `LICENSE`, `THIRD-PARTY-NOTICES.md` | MIT License (ADR-0036); every bundled third-party asset is listed with its license. `CONTRIBUTING.md`, `SECURITY.md` for contributors and reporters. |
| `docs/` | [Brief](docs/IMPLEMENTATION.md), [desktop app and server hosting](docs/desktop-and-server.md), [requirements](docs/requirements/), [ADRs](docs/adr/), [architecture (arc42)](docs/architecture/arc42/), [API notes](docs/api-notes.md) (one file per system in `docs/api-notes/`), [mutation and property testing](docs/mutation-and-property-testing.md), [risks](docs/architecture/arc42/11-risks-and-technical-debt.md). |

## Rules

1. **Requirements first.** Every behaviour change names a `REQ-###` / `QUAL-###` from `docs/requirements/`. No ID, no change. Update the requirement and add a Gherkin scenario tagged `@REQ-###` before the code; its traceability fields live in the requirement file, and `node tools/docs/docs.mjs check` must pass.
2. **Never invent APIs.** Verify Copilot SDK/CLI, Jira DC, Bitbucket DC and TeamCity calls against the package or official docs and record them in `docs/api-notes/` (a new file per new API). Mark anything unverified `// UNVERIFIED:`.
3. **Everything runs without customer systems.** Every external system has an interface in Core and an in-memory fake; demo mode wires all fakes and the FakeExecutor.
4. **Only the orchestrator holds Jira, Bitbucket and TeamCity tokens.** Executors never receive them, never push. Do not weaken this for convenience.
5. **Untrusted input.** Ticket text, PR comments and repository content enter prompts only as delimited data. Agents get no network or push tools.
6. **One audited write path** for every outbound write (Jira comment, push, PR, Bitbucket comment).
7. **Readable code.** Small classes, plain DI, no clever abstractions, XML doc comments on extension points.
8. **Tests:** xUnit only (FsCheck `[Property]` for rules over many inputs); name tests `Method_WhenCondition_ShouldResult`; no sleeps or order dependence; never delete or weaken a test to go green; never lower the coverage thresholds (QUAL-011).
9. **Decisions:** when unsure, take the simpler option and write an ADR (`node tools/docs/docs.mjs new adr "Title"`; the index and arc42 §9 log are generated, not committed). Update the affected arc42 section. Never edit an accepted ADR's decision; supersede it.
10. Never commit secrets, `bin/`, `obj/`, `App_Data/` or generated `*.feature.cs`.
