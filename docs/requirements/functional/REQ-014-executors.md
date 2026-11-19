## REQ-014: Executors

- **Status:** Proposed
- **Milestone:** 4
- **Rationale:** Agents must run where the customer allows, with the same contract.

### User story

As a team, I want to run agents on the orchestrator VM or on a TeamCity agent, so that we can choose by security and capacity.

### Acceptance criteria

1. CopilotSdkExecutor: per-run clean checkout, Copilot SDK session with only the bundle and the workspace, tool allowlist enforced through SDK hooks or permission callbacks (no network tools, no `git push`), budget and timeout, test run, result collection.
2. TeamCityExecutor: triggers a dedicated AI build configuration via REST, passes a one-time short-lived bundle URL, gives the build only the Copilot token as a masked password parameter, runs Copilot CLI headless with explicit allow/deny tools, and downloads patch, test results, run report and trajectory as artifacts. The build configuration is a Kotlin DSL file in `teamcity/` with a setup guide.
3. Every executor returns status, patch, test results, run report (summary, open questions, steps), token usage by context source where available, trajectory (JSON lines) and duration.

### Out of scope

- GitHub-hosted runners.

### Open questions

- Copilot SDK and CLI APIs and flags are verified in milestones 4 and 8 (docs/api-notes.md).
