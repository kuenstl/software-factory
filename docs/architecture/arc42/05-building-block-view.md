# 5. Building block view

## Level 1: projects and dependency rules

```
                 Factory.Web  (composition root, JSON API, serves ui/, scheduler)
                 /     |     \          \
   Factory.Connectors  |  Factory.Executors  Factory.Persistence
                 \     |     /          /
                    Factory.Core  (domain model + ports)
```

- **Factory.Core** — entities (`Ticket`, `Refinement`, `Run`, `RunResult`,
  `ReviewFinding`, `AuditEntry`), ports (`Ports/`, `Execution/IExecutor`,
  `Audit/IAuditLog`, `Secrets/`, `Configuration/IConfigVersionSource`), the
  factory configuration (`Configuration/`), context bundles (`Bundles/`) and evidence bundles (`Evidence/`, REQ-j3p3, ADR-gs3c).
  No project references; YamlDotNet is its only package (ADR-0008).
- **Factory.Persistence** — `FactoryDbContext` (SQLite), migrations, `EfAuditLog` (ADR-0004).
- **Factory.Connectors** — real clients (`Jira/` or GitHub Issues in `GitHub/` as `Factory:IssueTracker` says, ADR-0055, with the GitHub token from the GitHub CLI's sign-in in `GhCliSecretProvider`, ADR-0056, `Bitbucket/` or `GitHub/` as `Factory:SourceControl` says, `TeamCity/` or GitHub Actions in `GitHub/` as `Factory:BuildServer` says, shared `Http/` and `Git/`, ADR-0034, ADR-0035), the text of PDF and Word context files in `Documents/` (ADR-0046) and the fakes in `Fakes/` (ADR-0007).
- **Factory.Executors** — `FakeExecutor`, `CopilotSdkExecutor` (with `ToolPolicy`; ADR-0010) on the Copilot runtime (`copilot-sdk`) or on `ClaudeRuntime` (`claude`, `Claude/`, Anthropic Messages API with the factory's own tools; ADR-0039), `BuildAgentExecutor` (Copilot CLI on a TeamCity agent or a GitHub Actions runner; ADR-0015, ADR-0035, `agent/`, `teamcity/`, `github-actions/`, docs/teamcity.md, docs/github-actions.md). `tools/Factory.CopilotCheck` is the manual check.
- **Factory.Web** — wires everything in `Hosting/FactoryServiceCollectionExtensions.cs` and its partial files (ADR-0062), serves the JSON API (`Api/`, REQ-019), its event stream of changed areas (`Api/EventEndpoints.cs`, `Hosting/ChangeFeed.cs`, `Hosting/ChangeFeedInterceptor.cs`, REQ-030, ADR-0032; a plan write's progress in `Hosting/PlanWritings.cs`, ADR-0076, a check against today's code in `Hosting/ScenarioCheckRuns.cs` and its automatic start in `Hosting/AutomaticScenarioChecks.cs`, ADR-mj3n, a running run's in `Hosting/RunProgress.cs`, ADR-0084) and the built UI at `/` (`Hosting/WebUi.cs`, ADR-0028). It has no pages of its own. The hostings are in `Hosting/Desktop/` (ADR-0030) and `Hosting/Server/` (REQ-018, ADR-0037).
- **desktop/** — the Tauri app (Rust, REQ-017, ADR-0038; closing its window asks "Hide" or "Quit" in a small window of its own, `dist/close.html`, ADR-0065, ADR-0069; its window has no system title bar, the UI draws one, ADR-0070). It talks to the backend only over HTTP on the loopback address (`/healthz`, `POST /api/backend/stop`) and shows the same UI as a browser; it references no .NET project. Its first-run wizard (`dist/setup.html`, `src/setup.rs`, ADR-0054, ADR-0059) asks for one repository address and the agent, and runs the backend executable's `setup check`, `setup save`, `setup reach` and `secrets set` commands (the Jira and TeamCity tokens beside their addresses, ADR-r3vr); the backend parses the address (`RepositoryUrl`), asks git whether a repository answers there (`RepositoryLookup`, isolated `git ls-remote`, ADR-nqp9) and finds the Copilot and Claude CLIs (`AgentDetection`). The factory's window opens the wizard through `window.factoryDesktop.openSetup()`, which navigates to `/desktop/setup`; the app catches that navigation (ADR-0057). A link to another site, such as an issue's page in Jira or on GitHub, opens in the system's browser instead of the window (`src/links.rs`, ADR-0080).
- **ui/** (not a .NET project) — the SvelteKit UI over `/api` (REQ-020, ADR-0019). It follows `DESIGN.md` (ADR-0011).

Enforced by `tests/Factory.Tests/Architecture/ArchitectureTests.cs`:
Core references nothing; Connectors and Executors reference only Core;
**Executors never reference Connectors** (QUAL-001); no source file outside
`OutboundWriter` calls a port's write method (QUAL-006).

## Level 2: Factory.Core

| Folder | Content |
| --- | --- |
| `Domain/` | Entities, `Attention` (REQ-016) |
| `Refinement/` | `RefinementConversation`, `RefinementDraft`, `GherkinExamples` (REQ-002), `RefinementContext` (REQ-037), `EarsRequirement` (REQ-038) |
| `Runs/` | `RunPlanner`, `NightClock`, `FailureCategories`, `RunList`, `StationTimes`, `FactoryMetrics`, `RunHistory` (REQ-003, REQ-006, REQ-023, REQ-029, REQ-035) |
| `Guard/` | `PatchGuard`, `UnifiedDiff` (REQ-012) |
| `Verification/` | Verification ports, fail-to-pass and pass-to-pass outcomes (REQ-013, REQ-027, REQ-022) |
| `Review/` | `DiffHunks`, `CodeContext`, `PathGlob`, `ReviewRules` (REQ-007) |
| `Bundles/` | `BundleStore`, `BundleValidator` (REQ-011) |
| `Configuration/` | `FactoryConfigLoader`, prompt templates (REQ-010) |
| `Outbound/` | `OutboundWriter` (QUAL-006) |
