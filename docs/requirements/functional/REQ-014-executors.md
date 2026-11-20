## REQ-014: Executors

- **Status:** Accepted
- **Milestone:** 4 (CopilotSdkExecutor), 8 (TeamCityExecutor)
- **Rationale:** Agents must run where the customer allows, with the same contract.

### User story

As a team, I want to run agents on the orchestrator VM or on a TeamCity agent, so that we can choose by security and capacity.

### Acceptance criteria

1. CopilotSdkExecutor: per-run clean checkout, Copilot SDK session with only the bundle and the workspace, tool allowlist enforced through SDK hooks or permission callbacks (no network tools, no `git push`), budget and timeout, test run, result collection.
2. TeamCityExecutor: triggers a dedicated AI build configuration via REST, passes a one-time short-lived bundle URL, gives the build only the Copilot token as a masked password parameter, runs Copilot CLI headless with explicit allow/deny tools, and downloads patch, test results, run report and trajectory as artifacts. The build configuration is a Kotlin DSL file in `teamcity/` with a setup guide.
3. Every executor returns status, patch, test results, run report (summary, open questions, steps), token usage by context source where available, trajectory (JSON lines) and duration.
4. The CopilotSdkExecutor clones the run's workspace from a local source repository the orchestrator provides and checks out the run's base commit; it never contacts Bitbucket and holds no Jira, Bitbucket or TeamCity token (QUAL-001).
5. The bundle is copied into the workspace under `.factory/bundle/`; the agent writes its run report to `.factory/run-report.md`. Neither is part of the patch.
6. Every tool request is decided by the run's tool policy before it runs: a request is allowed only when it matches an allowed tool of the run type and no denied tool; URL fetches, MCP and other unknown kinds, shell commands that chain or pipe other commands, shell commands that name a network tool or `git push`, and reads or writes outside the workspace are always denied; writes under a protected path or under `.factory/bundle/` are denied. Every decision is recorded in the trajectory.
7. The run stops with status `TimedOut` when it exceeds the budget's timeout and `BudgetExceeded` when it exceeds the token budget; the patch collected so far is still returned.
8. When the agent finishes normally, the executor collects the patch and then runs the run type's test command in the workspace, recording passed, failed and skipped tests and the output. After a timeout or budget stop the patch is collected but the tests are not run (the orchestrator's verification runs them, REQ-013).
9. A run with no change and at least one open question ends `Blocked`; a run whose test command fails ends `Failed`; otherwise `Succeeded`.

### Out of scope

- GitHub-hosted runners.

### Business rules

- Tool patterns in `run-types.yaml`: `read`, `write`, `shell(<command prefix>)`, `url`, `mcp`. Deny wins over allow.
- Token usage is reported per context source where the agent's runtime tells them apart; the Copilot SDK reports per model call, so the executor reports one source, `model`.

### Open questions

- The Copilot SDK was verified from its package (1.0.34: README, XML API docs, compile); a live session needs a Copilot login and is a manual check (docs/copilot-executor.md).
- Whether the Copilot CLI's `--allow-tool` syntax for headless runs (milestone 8) matches these patterns is checked in milestone 8.
