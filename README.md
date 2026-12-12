# Software Factory

A small self-hosted orchestrator with a web UI that runs AI coding agents
against a team's on-prem stack (Jira Data Center, Bitbucket Data Center,
TeamCity). It is the hands-on framework of the workshop *Die eigene Software
Factory*: refine tickets into specs, plan unattended overnight agent runs,
and review the resulting pull requests by risk.

## Try it (demo mode, no external systems)

Requires the .NET 10 SDK and git.

```bash
dotnet run --project src/Factory.Web       # http://localhost:5114
dotnet test SoftwareFactory.slnx
```

Demo mode wires in-memory fakes for Jira, Bitbucket and TeamCity, a
FakeExecutor with canned patches for [`samples/demo-repo`](samples/demo-repo),
and signs in a fixed dev user.

## Status

| Milestone | State | Details |
| --- | --- | --- |
| 1. Skeleton and demo mode | Done | [REQ-001](docs/requirements/functional/REQ-001-demo-mode.md), [ADR-0003](docs/adr/0003-demo-mode-with-fakes.md) |
| 2. Connectors | Done | [REQ-015](docs/requirements/functional/REQ-015-connectors.md), [API notes](docs/api-notes.md), [ADR-0007](docs/adr/0007-connectors-rest-git-and-recordings.md) |
| 3. Factory configuration and context bundle | Done | [REQ-010](docs/requirements/functional/REQ-010-factory-configuration.md), [REQ-011](docs/requirements/functional/REQ-011-context-bundle.md), [factory/README.md](factory/README.md) |
| UI refresh (Künstl brand, "Needs you" overview) | Done | [REQ-016](docs/requirements/functional/REQ-016-needs-you-overview.md), [DESIGN.md](DESIGN.md), [ADR-0011](docs/adr/0011-clean-light-ui-with-green-accents.md) |
| 4. Copilot SDK executor | Done; live run is a manual check | [REQ-014](docs/requirements/functional/REQ-014-executors.md), [docs/copilot-executor.md](docs/copilot-executor.md), [ADR-0010](docs/adr/0010-copilot-sdk-executor.md) |
| 5. Refinement chat | Done | [REQ-002](docs/requirements/functional/REQ-002-refinement-chat.md), [ADR-0012](docs/adr/0012-refinement-chat.md) |
| 6. Planner, scheduler, patch guard, verification, results, latest runs | Done | [REQ-003](docs/requirements/functional/REQ-003-run-planner.md) to [REQ-006](docs/requirements/functional/REQ-006-implementation-runs.md), [REQ-012](docs/requirements/functional/REQ-012-patch-guard.md), [REQ-013](docs/requirements/functional/REQ-013-verification.md), [ADR-0013](docs/adr/0013-night-pipeline-in-the-orchestrator.md) |
| 7. Risk-based review | Done; Copilot reviewer is a manual check | [REQ-007](docs/requirements/functional/REQ-007-risk-based-review.md), [ADR-0014](docs/adr/0014-risk-based-review.md) |
| 8. TeamCity executor | Done against the fakes; first real agent run is a manual check | [docs/teamcity.md](docs/teamcity.md), [docs/github-actions.md](docs/github-actions.md), [ADR-0015](docs/adr/0015-teamcity-executor.md), [ADR-0016](docs/adr/0016-hardening-the-teamcity-agent-run.md) |
| Workshop 2026 additions | Done | [REQ-022](docs/requirements/functional/REQ-022-refactoring-runs.md) to [REQ-025](docs/requirements/functional/REQ-025-tech-debt-scan.md), [REQ-027](docs/requirements/functional/REQ-027-bug-fix-runs.md) to [REQ-029](docs/requirements/functional/REQ-029-factory-retrospective.md), [REQ-035](docs/requirements/functional/REQ-035-metrics.md), [ADR-0023](docs/adr/0023-workshop-2026-agenda-additions.md), [ADR-0043](docs/adr/0043-metrics-page-replaces-the-morning-report.md) |
| 9. Hardening | In progress | Done: real mode [REQ-031](docs/requirements/functional/REQ-031-real-mode.md), source mirror [REQ-021](docs/requirements/functional/REQ-021-source-mirror.md), protected secret store [ADR-0030](docs/adr/0030-desktop-hosting-and-the-protected-secret-store.md), health page with connectivity checks and token expiry [REQ-008](docs/requirements/functional/REQ-008-health-and-settings.md) ([ADR-0078](docs/adr/0078-token-expiry-dates-are-recorded-with-the-token.md)), audit log page [REQ-009](docs/requirements/functional/REQ-009-audit-log.md). Open: laptop setup guide (`docs/setup-laptop.md`) with the BitLocker and git version checks |
| 10. Desktop app and server hosting | In progress | Done: API [REQ-019](docs/requirements/functional/REQ-019-web-api.md), Svelte UI [REQ-020](docs/requirements/functional/REQ-020-web-ui.md), server hosting [REQ-018](docs/requirements/functional/REQ-018-server-hosting.md), Tauri app and installers [ADR-0038](docs/adr/0038-desktop-app-starts-the-backend-detached.md). Open: first-run wizard and signing ([REQ-017](docs/requirements/functional/REQ-017-desktop-app-and-installer.md)). See [docs/desktop-and-server.md](docs/desktop-and-server.md) |

The plan is in [docs/IMPLEMENTATION.md](docs/IMPLEMENTATION.md); rules for
contributors and agents in [AGENTS.md](AGENTS.md).

## License

MIT, see [LICENSE](LICENSE). Bundled fonts and icons keep their own licenses
(SIL OFL 1.1 and ISC); they and the build dependencies are listed in
[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md). Contributions: see
[CONTRIBUTING.md](CONTRIBUTING.md); security reports: see [SECURITY.md](SECURITY.md).
