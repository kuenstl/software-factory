# Traceability

Requirement → Gherkin feature → tests → implementation. The Status column must
match the requirement's own file and index row (DocumentationTests).

## Functional requirements

| Requirement | Status | Gherkin feature | Tests | Implementation |
| --- | --- | --- | --- | --- |
| [REQ-001](functional/REQ-001-demo-mode.md) | Implemented | `Acceptance/Features/DemoMode.feature` | `Web/DemoModeTests`, `Executors/FakeExecutorTests`, `Connectors/Contracts/InMemoryContractTests` | `Factory.Web/Hosting/*`, `Factory.Connectors/Fakes/*`, `Factory.Executors/Fake/FakeExecutor.cs`, `samples/demo-repo` |
| [REQ-002](functional/REQ-002-refinement-chat.md) | Proposed | — | — | — |
| [REQ-003](functional/REQ-003-run-planner.md) | Proposed | — | — | — |
| [REQ-004](functional/REQ-004-scheduler.md) | Proposed | — | — | — |
| [REQ-005](functional/REQ-005-results-handling.md) | Proposed | — | — | — |
| [REQ-006](functional/REQ-006-morning-report.md) | Proposed | — | — | — |
| [REQ-007](functional/REQ-007-risk-based-review.md) | Proposed | — | — | — |
| [REQ-008](functional/REQ-008-health-and-settings.md) | Proposed | — | — | — |
| [REQ-009](functional/REQ-009-audit-log.md) | Proposed | — | `Persistence/EfAuditLogTests` (log only) | `Factory.Persistence/EfAuditLog.cs`, `Pages/AuditLog.razor` (partial) |
| [REQ-010](functional/REQ-010-factory-configuration.md) | Proposed | — | — | — |
| [REQ-011](functional/REQ-011-context-bundle.md) | Proposed | — | — | `Factory.Core/Bundles/ContextBundle.cs` (shape only) |
| [REQ-012](functional/REQ-012-patch-guard.md) | Proposed | — | — | — |
| [REQ-013](functional/REQ-013-verification.md) | Proposed | — | — | — |
| [REQ-014](functional/REQ-014-executors.md) | Proposed | — | — | `Factory.Core/Execution/IExecutor.cs` (contract only) |
| [REQ-015](functional/REQ-015-connectors.md) | Implemented | `Acceptance/Features/Connectors.feature` | `Connectors/Contracts/*`, `Connectors/JiraClientTests`, `Connectors/BitbucketClientTests`, `Connectors/TeamCityClientTests`, `Connectors/GitCliPusherTests`, `Web/ConnectorWiringTests` | `Factory.Connectors/Jira/*`, `Factory.Connectors/Bitbucket/*`, `Factory.Connectors/TeamCity/*`, `Factory.Connectors/Http/*`, `Factory.Web/Hosting/FactoryServiceCollectionExtensions.cs` (`AddFactoryConnectors`) |

## Quality requirements

| Requirement | Status | Verified by |
| --- | --- | --- |
| [QUAL-001](quality-requirements.md#qual-001-executors-never-hold-tokens) | Accepted | `Architecture/ArchitectureTests` (project and assembly references) |
| [QUAL-002](quality-requirements.md#qual-002-hidden-scenarios-stay-in-the-orchestrator) | Accepted | — (milestone 3) |
| [QUAL-003](quality-requirements.md#qual-003-runs-without-customer-systems) | Implemented | `DemoMode.feature`, `Web/DemoModeTests` |
| [QUAL-004](quality-requirements.md#qual-004-untrusted-input) | Accepted | — (milestone 3 prompt rendering) |
| [QUAL-005](quality-requirements.md#qual-005-secrets) | Accepted | `Web/ConnectorWiringTests`, `Web/EnvironmentSecretProviderTests`, `Connectors/GitCliPusherTests` (token masking); DPAPI-NG provider in milestone 9 |
| [QUAL-006](quality-requirements.md#qual-006-one-audited-write-path) | Accepted | — (milestone 5) |
| [QUAL-007](quality-requirements.md#qual-007-reproducible-runs) | Accepted | `Connectors/InMemoryBitbucketTests` (deterministic commits) |
| [QUAL-008](quality-requirements.md#qual-008-traceability) | Implemented | `Documentation/DocumentationTests` |
| [QUAL-009](quality-requirements.md#qual-009-readable-for-workshop-participants) | Accepted | Review |
| [QUAL-010](quality-requirements.md#qual-010-transport-and-sensitive-data) | Accepted | `Web/ConnectorWiringTests` (connector URLs HTTPS only); host HTTPS in milestone 9 |
