# Architecture decision records

New decision: copy [template.md](template.md), take the next number, add a row
below. Never edit the decision of an accepted ADR; supersede it.

| ADR | Title | Status |
| --- | --- | --- |
| [ADR-0001](0001-record-architecture-decisions.md) | Record architecture decisions | Accepted |
| [ADR-0002](0002-solution-layout.md) | Solution layout and dependency direction | Accepted |
| [ADR-0003](0003-demo-mode-with-fakes.md) | Demo mode with in-memory fakes and a FakeExecutor | Accepted |
| [ADR-0004](0004-ef-core-with-sqlite.md) | EF Core with SQLite | Accepted |
| [ADR-0005](0005-testing-stack.md) | xUnit and Reqnroll in one test project; documentation checks as tests | Accepted |
| [ADR-0006](0006-dotnet-10-blazor-server.md) | .NET 10 LTS, Blazor interactive server, pinned packages | Accepted |
| [ADR-0007](0007-connectors-rest-git-and-recordings.md) | Connectors over plain HttpClient, pushes with git, recordings from vendor docs | Accepted |
| [ADR-0008](0008-factory-configuration-and-bundles.md) | Factory configuration in YAML and Markdown, bundles as validated folder plus zip | Accepted |
| [ADR-0009](0009-ui-in-the-company-brand.md) | The UI follows the Künstl brand, with self-hosted fonts and a "Needs you" overview | Superseded by ADR-0011 |
| [ADR-0010](0010-copilot-sdk-executor.md) | Copilot SDK executor with a local source repository and a policy in code | Accepted |
| [ADR-0011](0011-clean-light-ui-with-green-accents.md) | A clean, light UI with green accents replaces the print-style brand look | Accepted |
| [ADR-0012](0012-refinement-chat.md) | Refinement as a pure state machine, agents behind a port, one outbound writer | Accepted |
| [ADR-0013](0013-night-pipeline-in-the-orchestrator.md) | The night runs in the orchestrator: in-process scheduler, guard before verification, verification on a clean clone | Accepted |
| [ADR-0014](0014-risk-based-review.md) | Risk-based review per hunk: zone first, two fresh reviewer passes, posting only on request | Accepted |
| [ADR-0015](0015-teamcity-executor.md) | TeamCity executor: one-time bundle link, Copilot CLI on the agent, results as artifacts | Accepted; the link lifetime is superseded by ADR-0016 |
| [ADR-0016](0016-hardening-the-teamcity-agent-run.md) | Hardening the TeamCity agent run: the agent is treated as hostile after it starts | Accepted |
| [ADR-0017](0017-production-hosting.md) | Production hosting: Windows service under a gMSA, Negotiate with one AD group, Data Protection secrets, Bitbucket mirror | Accepted; startup sync, file permissions and the mirror amended by ADR-0018 |
| [ADR-0018](0018-production-hosting-after-review.md) | Production hosting after review: background startup sync, shared file access, a mirror agents cannot turn against the token | Accepted |
| [ADR-0026](0026-task-loop-driven-by-the-orchestrator.md) | Small tasks with a review per task, driven by the orchestrator (Superpowers task loop) | Accepted |
