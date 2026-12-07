## REQ-015: Real connectors

- **Status:** Implemented
- **Milestone:** 2
- **Rationale:** The factory must work against the team's on-prem stack.

### User story

As a team, I want real Jira DC, Bitbucket DC and TeamCity clients behind the same interfaces as the fakes, so that production and demo behave alike.

### Acceptance criteria

1. Jira DC, Bitbucket DC and TeamCity REST clients implement `IIssueTracker`, `ISourceControl` and `IBuildServer`.
2. Contract tests run against the fakes and the clients; each call has a recorded-response test.
3. `docs/api-notes.md` lists every endpoint used with a link to its documentation.
4. A factory branch is pushed with git over HTTPS with the Bitbucket token as bearer header; an existing branch is never overwritten, and the token never appears on a command line or in an error message.
5. Base URLs must be absolute HTTPS URLs, checked at startup; tokens are read by secret name from the secrets provider, never from configuration.

### Business rules

- "Not found" is `null` for `GetIssueAsync`, `GetPullRequestAsync` and `GetBuildAsync`, and `KeyNotFoundException` for every other call, in fakes and clients alike. Any other error is a `ConnectorException`.
- `ListIssuesAsync` returns issues without comments; `GetIssueAsync` includes them.

### Out of scope

- GitHub: REQ-017 adds it as a further provider (ADR-0019).
- Running the contract tests against a live system (a subclass of the contract can do that against a test instance; see `IssueTrackerContract`).

### Open questions

- How the customer stores acceptance criteria in Jira: the client supports one custom text field (`Factory:Jira:AcceptanceCriteriaField`); confirm with the team.
- Unverified against a live server (marked `UNVERIFIED` in code): the read shape of Jira's `parent` field, the unit of Bitbucket's `createdDate` (epoch milliseconds assumed), TeamCity's status code for an unknown build configuration.
- AC2 is met for the fakes (contract tests) and for the clients (recorded-response tests). The clients do not run the contract tests, because that needs a stateful Jira/Bitbucket/TeamCity; replacing the documentation-built recordings with real ones is the next step.
