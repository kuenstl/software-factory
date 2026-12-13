## REQ-015: Real connectors

- **Status:** Implemented
- **Milestone:** 2
- **Rationale:** The factory must work against the team's on-prem stack.
- **Gherkin:** `Acceptance/Features/Connectors.feature`
- **Tests:** `Connectors/Contracts/*`, `Connectors/JiraClientTests`, `Connectors/BitbucketClientTests`, `Connectors/RateLimitRetryHandlerTests`, `Connectors/TeamCityClientTests`, `Connectors/GitCliPusherTests`, `Web/ConnectorWiringTests`
- **Implementation:** `Factory.Core/Secrets/GitIsolation.cs`, `Factory.Connectors/Jira/*`, `Factory.Connectors/Bitbucket/*`, `Factory.Connectors/Git/*`, `Factory.Connectors/TeamCity/*`, `Factory.Connectors/Http/*`, `Factory.Web/Hosting/FactoryServiceCollectionExtensions.cs` (`AddFactoryConnectors`)

### User story

As a team, I want real Jira DC, Bitbucket DC and TeamCity clients behind the same interfaces as the fakes, so that production and demo behave alike.

### Acceptance criteria

1. Jira DC, Bitbucket DC and TeamCity REST clients implement `IIssueTracker`, `ISourceControl` and `IBuildServer`.
2. Contract tests run against the fakes and the clients; each call has a recorded-response test.
3. `docs/api-notes.md` lists every endpoint used with a link to its documentation.
4. A factory branch is pushed with git over HTTPS with the Bitbucket token as bearer header; an existing branch is never overwritten, and the token never appears on a command line or in an error message. Git reads no global or system configuration and runs no hooks; the header is scoped to the remote (`http.<remote>.extraHeader`), redirects are not followed, only `https` (and local paths) are allowed, and every git command has a time limit (`GitTimeout`, 10 minutes). Settings the host needs go into `Factory:Bitbucket:GitConfig` (ADR-0018).
6. `IBuildServer.CancelBuildAsync` cancels a queued build through the build queue and a running build through builds, without re-queueing; a finished build is left as it is.
5. Base URLs must be absolute HTTPS URLs, checked at startup; tokens are read by secret name from the secrets provider, never from configuration.
7. A Bitbucket request refused by Bitbucket's rate limit (`429 Too Many Requests`) is sent again, at most 3 times, after the wait `Retry-After` names (at most 30 seconds) or else after 1, 2 and 4 seconds; after that the 429 is reported as a connector error.
8. A pull request description longer than `Factory:Bitbucket:MaxDescriptionLength` (32000 characters by default) is cut to that length and ends with a note that it was cut and where the full run report is.
9. `ISourceControl.GetPullRequestDiffAsync` returns a git-style unified diff: Bitbucket's raw diff names the files `src://<path>` and `dst://<path>`, and the client gives them git's `a/` and `b/` prefixes in the file header lines (`diff --git`, `---`, `+++`), so that the review reads the same paths as from GitHub and the executor's patch. Lines of a hunk are never changed.

### Business rules

- "Not found" is `null` for `GetIssueAsync`, `GetPullRequestAsync` and `GetBuildAsync`, and `KeyNotFoundException` for every other call, in fakes and clients alike. Any other error is a `ConnectorException`.
- `ListIssuesAsync` returns issues without comments; `GetIssueAsync` includes them.

### Out of scope

- GitHub-hosted repositories: REQ-032.
- Running the contract tests against a live system (a subclass of the contract can do that against a test instance; see `IssueTrackerContract`).

### Open questions

- How the customer stores acceptance criteria in Jira: the client supports one custom text field (`Factory:Jira:AcceptanceCriteriaField`); confirm with the team. Issue types, required fields, epics and the workflow of a customised project: REQ-jby9.
- Unverified against a live server (marked `UNVERIFIED` in code): the read shape of Jira's `parent` field, whether Bitbucket's 429 carries `Retry-After`, TeamCity's status code for an unknown build configuration. Verified on a sandbox Bitbucket 10.5.4 (docs/bitbucket-sandbox.md): `createdDate` is epoch milliseconds, and a description of 32769 characters is refused ("between 1 and 32768 characters").
- AC2 is met for the fakes (contract tests) and for the clients (recorded-response tests). The clients do not run the contract tests, because that needs a stateful Jira/Bitbucket/TeamCity. The Jira and Bitbucket recordings are real responses from the local sandboxes (ADR-jch7); TeamCity's are still built from the documentation until its sandbox has been run (docs/teamcity-sandbox.md).
