## REQ-005: Results handling

- **Status:** Proposed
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

### Out of scope

- Merging. The framework never auto-merges.

### Open questions

- None.
