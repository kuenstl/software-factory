## REQ-005: Results handling

- **Status:** Implemented
- **Milestone:** 6
- **Rationale:** A successful run must reach the team as a reviewable pull request.
- **Gherkin:** `Acceptance/Features/DemoNight.feature`, `Acceptance/Features/RunReportModel.feature`
- **Tests:** `Refinements/OutboundWriterTests` (guarded secrets), `Runs/NightRunnerTests` (publishing fails part way, the model line), `Connectors/GitCliPusherTests` (verified base commit)
- **Implementation:** `Factory.Web/Hosting/NightRunner.cs` (`PublishAsync`), `Factory.Core/Outbound/OutboundWriter.cs`, `Factory.Core/Secrets/SecretLeakCheck.cs`

### User story

As a developer, I want each successful run to become a pull request linked to its ticket, so that I can review it in the morning.

### Acceptance criteria

1. For each successful run that passed the patch guard the orchestrator pushes a branch `factory/<ticket>-<run>`. Its one commit sits on the base commit the patch was verified on, not on the base branch's current tip; a base commit that is no longer among the branch's last `BaseFetchDepth` commits (200) fails the push (ADR-0018).
2. It opens a Bitbucket pull request with the run report as description.
3. It comments the pull request link on the Jira ticket.
4. It triggers the risk-based review (REQ-007).
5. Every one of these writes goes through the single audited outbound write path (QUAL-006).
6. The pull request's title is `<ticket>: <summary> (run <id>)` and its description is the run report (summary, steps, open questions, scenario score, tests). The tests line says whether the tests passed on the clean checkout (the exit code) and that the counts are what the test output reports, since the agent's code writes that output.
7. A rejected, failed, blocked or stopped run pushes nothing.
8. When publishing fails part way (for example the Jira comment after the pull request opened), the run ends `Failed` with category infrastructure, and the branch and pull request already created are recorded on the run.
9. No write sends the value of one of the factory's own tokens (the Jira, Bitbucket, TeamCity and Copilot tokens), as written or Base64-encoded, in a patch, commit message, pull request, comment, sub-task or build parameter; such a write is refused and audited as failed, naming the secret but never its value (ADR-0018).
10. The run report names the model the executor asked for (`- Model: <id>`, REQ-014 AC15), and the run stores it. When neither the run type nor the executor's configuration names one, and the runtime has no fixed default of the factory's, the line says the agent's runtime chose its own default.

### Business rules

- Triggering the risk-based review records that the pull request awaits review; the review itself is REQ-007 (milestone 7).

### Out of scope

- Merging. The framework never auto-merges.

### Open questions

- None.
