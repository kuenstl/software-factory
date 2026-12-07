# 9. Architecture decisions

Significant decisions are recorded as ADRs in [docs/adr/](../../adr/)
(ADR-0001). Every ADR has one row here and one in the
[ADR index](../../adr/README.md), with the same status as the ADR itself and,
here, the same date. `DocumentationTests` fails the build otherwise (QUAL-008).

## When to write an ADR

- A dependency or layering rule changes (§5).
- A framework, platform or major library is introduced, replaced or removed.
- A trust-boundary rule or an outbound write path changes (§3, QUAL-001, QUAL-006).
- A decision is expensive to reverse, or you were unsure and took the simpler option (AGENTS.md rule 9).

## Decision log

| ADR | Title | Status | Date |
| --- | --- | --- | --- |
| [ADR-0001](../../adr/0001-record-architecture-decisions.md) | Record architecture decisions | Accepted | 2026-11-19 |
| [ADR-0002](../../adr/0002-solution-layout.md) | Solution layout and dependency direction | Accepted | 2026-11-19 |
| [ADR-0003](../../adr/0003-demo-mode-with-fakes.md) | Demo mode with in-memory fakes and a FakeExecutor | Accepted | 2026-11-19 |
| [ADR-0004](../../adr/0004-ef-core-with-sqlite.md) | EF Core with SQLite | Accepted | 2026-11-19 |
| [ADR-0005](../../adr/0005-testing-stack.md) | xUnit and Reqnroll in one test project; documentation checks as tests | Accepted | 2026-11-19 |
| [ADR-0006](../../adr/0006-dotnet-10-blazor-server.md) | .NET 10 LTS, Blazor interactive server, pinned packages | Accepted | 2026-11-19 |
| [ADR-0007](../../adr/0007-connectors-rest-git-and-recordings.md) | Connectors over plain HttpClient, pushes with git, recordings from vendor docs | Accepted | 2026-11-19 |
| [ADR-0008](../../adr/0008-factory-configuration-and-bundles.md) | Factory configuration in YAML and Markdown, bundles as validated folder plus zip | Accepted | 2026-11-20 |
| [ADR-0009](../../adr/0009-ui-in-the-company-brand.md) | The UI follows the Künstl brand, with self-hosted fonts and a "Needs you" overview | Superseded by ADR-0011 | 2026-11-20 |
| [ADR-0010](../../adr/0010-copilot-sdk-executor.md) | Copilot SDK executor with a local source repository and a policy in code | Accepted | 2026-11-20 |
| [ADR-0011](../../adr/0011-clean-light-ui-with-green-accents.md) | A clean, light UI with green accents replaces the print-style brand look | Accepted | 2026-11-20 |
| [ADR-0012](../../adr/0012-refinement-chat.md) | Refinement as a pure state machine, agents behind a port, one outbound writer | Accepted | 2026-11-21 |
| [ADR-0013](../../adr/0013-night-pipeline-in-the-orchestrator.md) | The night runs in the orchestrator: in-process scheduler, guard before verification, verification on a clean clone | Accepted | 2026-11-21 |
| [ADR-0014](../../adr/0014-risk-based-review.md) | Risk-based review per hunk: zone first, two fresh reviewer passes, posting only on request | Accepted | 2026-11-22 |
| [ADR-0015](../../adr/0015-teamcity-executor.md) | TeamCity executor: one-time bundle link, Copilot CLI on the agent, results as artifacts | Accepted; the link lifetime is superseded by ADR-0016 | 2026-11-23 |
| [ADR-0016](../../adr/0016-hardening-the-teamcity-agent-run.md) | Hardening the TeamCity agent run: the agent is treated as hostile after it starts | Accepted | 2026-11-23 |
| [ADR-0024](../../adr/0024-arc42-coverage-gate-and-ci.md) | arc42 documentation, a ratcheting coverage gate and CI | Accepted | 2026-11-24 |
| [ADR-0025](../../adr/0025-component-tests-for-blazor-pages.md) | Component tests for the Blazor pages with bUnit | Accepted | 2026-11-24 |
