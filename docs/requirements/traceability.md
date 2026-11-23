# Traceability

Requirement → Gherkin feature → tests → implementation. The Status column must
match the requirement's own file and index row (DocumentationTests).

## Functional requirements

| Requirement | Status | Gherkin feature | Tests | Implementation |
| --- | --- | --- | --- | --- |
| [REQ-001](functional/REQ-001-demo-mode.md) | Implemented | `Acceptance/Features/DemoMode.feature` | `Web/DemoModeTests`, `Executors/FakeExecutorTests`, `Connectors/Contracts/InMemoryContractTests` | `Factory.Web/Hosting/*`, `Factory.Connectors/Fakes/*`, `Factory.Executors/Fake/FakeExecutor.cs`, `samples/demo-repo` |
| [REQ-002](functional/REQ-002-refinement-chat.md) | Implemented | `Acceptance/Features/RefinementChat.feature` | `Refinements/GherkinTests`, `Refinements/RefinementConversationTests`, `Refinements/RefinementDraftTests`, `Refinements/CopilotRefinementAgentTests`, `Web/DemoModeTests` | `Factory.Core/Refinement/*`, `Factory.Executors/Fake/DemoRefinementAgent.cs`, `Factory.Executors/Copilot/CopilotRefinementAgent.cs`, `Factory.Web/Hosting/RefinementService.cs`, `Pages/RefinementList.razor`, `Pages/RefinementChat.razor` |
| [REQ-003](functional/REQ-003-run-planner.md) | Implemented | `Acceptance/Features/DemoNight.feature` | `Runs/RunPlannerTests`, `Runs/NightClockTests` | `Factory.Core/Runs/RunPlanner.cs`, `Factory.Core/Runs/NightClock.cs`, `Factory.Web/Hosting/RunPlanningService.cs`, `Pages/RunPlanner.razor` |
| [REQ-004](functional/REQ-004-scheduler.md) | Implemented | `Acceptance/Features/DemoNight.feature` | `Runs/NightClockTests` | `Factory.Web/Hosting/NightRunner.cs` (`NightRunner`, `NightScheduler`) |
| [REQ-005](functional/REQ-005-results-handling.md) | Implemented | `Acceptance/Features/DemoNight.feature` | `Refinements/OutboundWriterTests` | `Factory.Web/Hosting/NightRunner.cs` (`PublishAsync`), `Factory.Core/Outbound/OutboundWriter.cs` |
| [REQ-006](functional/REQ-006-morning-report.md) | Implemented | `Acceptance/Features/DemoNight.feature` | `Runs/MorningReportTests` | `Factory.Core/Runs/MorningReport.cs`, `Factory.Core/Runs/FailureCategories.cs`, `Pages/MorningReport.razor` |
| [REQ-007](functional/REQ-007-risk-based-review.md) | Implemented | `Acceptance/Features/ReviewBoard.feature` | `Review/ReviewRulesTests`, `Review/CodeContextTests`, `Review/ReviewersTests`, `Review/AutoPostTests` | `Factory.Core/Review/*`, `Factory.Core/Domain/PullRequestReview.cs`, `Factory.Executors/Fake/DemoHunkReviewer.cs`, `Factory.Executors/Copilot/CopilotHunkReviewer.cs`, `Factory.Executors/Verification/GitPatchedFiles.cs`, `Factory.Web/Hosting/ReviewService.cs`, `Pages/ReviewBoard.razor` |
| [REQ-008](functional/REQ-008-health-and-settings.md) | Proposed | — | — | — |
| [REQ-009](functional/REQ-009-audit-log.md) | Proposed | — | `Persistence/EfAuditLogTests` (log only) | `Factory.Persistence/EfAuditLog.cs`, `Pages/AuditLog.razor` (partial) |
| [REQ-010](functional/REQ-010-factory-configuration.md) | Implemented | `Acceptance/Features/FactoryConfiguration.feature` | `Configuration/FactoryConfigLoaderTests`, `Configuration/PromptTemplateTests`, `Web/GitConfigVersionSourceTests`, `Web/DemoModeTests` (health page) | `Factory.Core/Configuration/*`, `Factory.Web/Hosting/GitConfigVersionSource.cs`, `Factory.Web/Hosting/FactoryConfigSource.cs`, `Pages/Health.razor`, `factory/` |
| [REQ-011](functional/REQ-011-context-bundle.md) | Implemented | `Acceptance/Features/ContextBundle.feature` | `Bundles/BundleStoreTests`, `Bundles/BundleValidatorTests` | `Factory.Core/Bundles/*` |
| [REQ-012](functional/REQ-012-patch-guard.md) | Implemented | `Acceptance/Features/DemoNight.feature` | `Runs/PatchGuardTests` | `Factory.Core/Guard/*` |
| [REQ-013](functional/REQ-013-verification.md) | Implemented | `Acceptance/Features/DemoNight.feature` | `Verification/GitVerifierTests` | `Factory.Core/Verification/*`, `Factory.Executors/Verification/*`, `Factory.Web/Hosting/DemoSourceMirror.cs` |
| [REQ-014](functional/REQ-014-executors.md) | Implemented | `Acceptance/Features/CopilotSdkExecutor.feature`, `Acceptance/Features/TeamCityExecutor.feature` | `Executors/ToolPolicyTests`, `Executors/CopilotSdkExecutorTests`, `Executors/TeamCityExecutorTests`, `Executors/BundleLinksTests`, `Executors/AgentScriptTests`, `Connectors/TeamCityClientTests` | `Factory.Executors/Copilot/*`, `Factory.Executors/TeamCity/*`, `Factory.Executors/Fake/DemoTeamCityAgent.cs`, `Factory.Core/Execution/BundleLinks.cs`, `Factory.Web/Hosting/BundleEndpoint.cs`, `teamcity/` |
| [REQ-016](functional/REQ-016-needs-you-overview.md) | Implemented | `Acceptance/Features/NeedsYou.feature` | `Domain/AttentionTests`, `Web/DemoModeTests` | `Factory.Core/Domain/Attention.cs`, `Pages/Home.razor`, `Layout/NavMenu.razor` |
| [REQ-015](functional/REQ-015-connectors.md) | Implemented | `Acceptance/Features/Connectors.feature` | `Connectors/Contracts/*`, `Connectors/JiraClientTests`, `Connectors/BitbucketClientTests`, `Connectors/TeamCityClientTests`, `Connectors/GitCliPusherTests`, `Web/ConnectorWiringTests` | `Factory.Connectors/Jira/*`, `Factory.Connectors/Bitbucket/*`, `Factory.Connectors/TeamCity/*`, `Factory.Connectors/Http/*`, `Factory.Web/Hosting/FactoryServiceCollectionExtensions.cs` (`AddFactoryConnectors`) |
| [REQ-017](functional/REQ-017-task-loop.md) | Implemented | `Acceptance/Features/TaskLoop.feature` | `TaskLoop/TaskLoopRunnerTests`, `TaskLoop/TaskLoopRulesTests`, `TaskLoop/TaskBundlesTests`, `TaskLoop/CopilotTaskPlannerTests`, `TaskLoop/CopilotTaskReviewerTests`, `TaskLoop/DemoTaskPlannerTests`, `TaskLoop/DemoTaskReviewerTests`, `Executors/FakeExecutorTests`, `Executors/CopilotSdkExecutorTests`, `Configuration/FactoryConfigLoaderTests`, `Configuration/PromptTemplateTests`, `Runs/RunPlannerTests`, `Runs/MorningReportTests` | `Factory.Core/TaskLoop/*`, `Factory.Executors/TaskLoop/TaskLoopRunner.cs`, `Factory.Executors/Fake/DemoTaskPlanner.cs`, `Factory.Executors/Fake/DemoTaskReviewer.cs`, `Factory.Executors/Copilot/CopilotTaskPlanner.cs`, `Factory.Executors/Copilot/CopilotTaskReviewer.cs`, `Factory.Web/Hosting/NightRunner.cs`, `factory/task-loop/`, `factory/prompts/implement-in-tasks/` |

## Quality requirements

| Requirement | Status | Verified by |
| --- | --- | --- |
| [QUAL-001](quality-requirements.md#qual-001-executors-never-hold-tokens) | Accepted | `Architecture/ArchitectureTests` (project and assembly references), `Executors/ToolPolicyTests` (no remote git), `CopilotSdkExecutor.feature` |
| [QUAL-002](quality-requirements.md#qual-002-hidden-scenarios-stay-in-the-orchestrator) | Accepted | `ContextBundle.feature`, `Bundles/BundleStoreTests`, `Bundles/BundleValidatorTests`; storage of hidden scenarios with the refinement in milestone 5 |
| [QUAL-003](quality-requirements.md#qual-003-runs-without-customer-systems) | Implemented | `DemoMode.feature`, `Web/DemoModeTests` |
| [QUAL-004](quality-requirements.md#qual-004-untrusted-input) | Accepted | `FactoryConfiguration.feature`, `Configuration/PromptTemplateTests`, `Bundles/BundleStoreTests` (task.md), `Executors/ToolPolicyTests`, `CopilotSdkExecutor.feature` |
| [QUAL-005](quality-requirements.md#qual-005-secrets) | Accepted | `Web/ConnectorWiringTests`, `Web/EnvironmentSecretProviderTests`, `Connectors/GitCliPusherTests` (token masking); DPAPI-NG provider in milestone 9 |
| [QUAL-006](quality-requirements.md#qual-006-one-audited-write-path) | Accepted | `Architecture/ArchitectureTests` (no write outside OutboundWriter), `Refinements/OutboundWriterTests`, `RefinementChat.feature`; pushes, PRs and Bitbucket comments join in milestones 6 and 7 |
| [QUAL-007](quality-requirements.md#qual-007-reproducible-runs) | Accepted | `Connectors/Contracts/InMemoryContractTests` (deterministic commits), `Web/GitConfigVersionSourceTests`, `ContextBundle.feature` (replay) |
| [QUAL-008](quality-requirements.md#qual-008-traceability) | Implemented | `Documentation/DocumentationTests` |
| [QUAL-009](quality-requirements.md#qual-009-readable-for-workshop-participants) | Accepted | Review |
| [QUAL-010](quality-requirements.md#qual-010-transport-and-sensitive-data) | Accepted | `Web/ConnectorWiringTests` (connector URLs HTTPS only); host HTTPS in milestone 9 |
