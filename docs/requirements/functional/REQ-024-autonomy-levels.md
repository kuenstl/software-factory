## REQ-024: Autonomy levels

- **Status:** Implemented
- **Milestone:** Workshop 2026
- **Rationale:** The workshop decides per kind of work how far agents may go alone; the factory must make that decision explicit and enforce it (ADR-0023).
- **Gherkin:** `Acceptance/Features/Autonomy.feature`, `Acceptance/Features/CopilotSdkExecutor.feature` (report-only run)
- **Tests:** `Configuration/FactoryConfigLoaderTests` (autonomy), `Runs/PatchGuardTests` (report), `Runs/RunPlannerTests` (report), `Executors/ToolPolicyTests` (report-only), `Executors/CopilotSdkExecutorTests` (report-only), `Executors/BuildAgentExecutorTests` (report-only)
- **Implementation:** `Factory.Core/Configuration/FactoryConfig.cs` (`Autonomy`), `Factory.Core/Configuration/FactoryConfigLoader.cs`, `Factory.Core/Bundles/BundleBuilder.cs` (`RunManifest.ReportOnly`), `Factory.Executors/Copilot/ToolPolicy.cs`, `Factory.Executors/Copilot/CopilotSdkExecutor.cs`, `Factory.Executors/BuildAgent/BuildAgentExecutor.cs`, `Factory.Executors/BuildAgent/CopilotCli.cs`, `Factory.Core/Guard/PatchGuard.cs`, `Factory.Core/Runs/RunPlanner.cs`, `Factory.Web/Hosting/NightRunner.cs`, `ui/src/routes/runs/*`, `ui/src/routes/implementation/*`

### User story

As a team, I want each run type to declare how far the factory takes its runs on its own, so that we raise autonomy one step at a time and the factory never goes further than we decided.

### Acceptance criteria

1. A run type in `run-types.yaml` may set `autonomy` to `report`, `branch` or `pull-request`; without it the level is `pull-request`. Any other value is a configuration problem.
2. `report`: the patch guard rejects any change to a file. A run without changes succeeds without verification, and nothing is written to Jira or Bitbucket; its report, open questions and steps are the result. The agent may write its run report (`.factory/run-report.md`) and no other file, even where the run type denies `write`; every executor reports such a run as succeeded although it has no patch, and its open questions are findings, not a reason to block.
3. `branch`: a verified patch is pushed to a branch and Jira gets a comment naming the branch; no pull request is opened and no review runs.
4. `report` runs can be planned for any synced ticket; the other levels need an approved refinement as before (REQ-003).
5. The run planner shows the selected run type's level and what it means.
6. `pull-request` keeps today's behaviour: branch, pull request, Jira comment and the risk-based review (REQ-005, REQ-007).
7. The Implementation page (REQ-006) shows a branch without a pull request as such.

### Out of scope

- A level that merges: merging stays a person's decision (brief, out of scope).

### Open questions

- None.
