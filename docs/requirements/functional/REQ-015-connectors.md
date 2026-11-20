## REQ-015: Real connectors

- **Status:** Proposed
- **Milestone:** 2
- **Rationale:** The factory must work against the team's on-prem stack.

### User story

As a team, I want real Jira DC, Bitbucket DC and TeamCity clients behind the same interfaces as the fakes, so that production and demo behave alike.

### Acceptance criteria

1. Jira DC, Bitbucket DC and TeamCity REST clients implement `IIssueTracker`, `ISourceControl` and `IBuildServer`.
2. Contract tests run against the fakes and the clients; each call has a recorded-response test.
3. `docs/api-notes.md` lists every endpoint used with a link to its documentation.

### Out of scope

- GitHub-hosted repositories.

### Open questions

- How the customer stores acceptance criteria in Jira (custom field or description section).
