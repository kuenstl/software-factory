## REQ-005: Results handling

- **Status:** Implemented
- **Milestone:** 6
- **Rationale:** A successful run must reach the team as a reviewable pull request.

### User story

As a developer, I want each successful run to become a pull request linked to its ticket, so that I can review it in the morning.

### Acceptance criteria

1. For each successful run that passed the patch guard the orchestrator pushes a branch `factory/<ticket>-<run>`.
2. It opens a Bitbucket pull request with the run report as description.
3. It comments the pull request link on the Jira ticket.
4. It triggers the risk-based review (REQ-007).
5. Every one of these writes goes through the single audited outbound write path (QUAL-006).
6. The pull request's title is `<ticket>: <summary> (run <id>)` and its description is the run report (summary, steps, open questions, scenario score, tests).
7. A rejected, failed, blocked or stopped run pushes nothing.
8. When publishing fails part way (for example the Jira comment after the pull request opened), the run ends `Failed` with category infrastructure, and the branch and pull request already created are recorded on the run.

### Business rules

- Triggering the risk-based review records that the pull request awaits review; the review itself is REQ-007 (milestone 7).

### Out of scope

- Merging. The framework never auto-merges.

### Open questions

- None.
