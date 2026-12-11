## REQ-032: Choosing the source control system

- **Status:** Implemented
- **Milestone:** 10
- **Rationale:** Not every team keeps its code on Bitbucket Data Center. A team on github.com or GitHub Enterprise Server should be able to run the factory by changing configuration, not code (ADR-0034).
- **Gherkin:** `Acceptance/Features/SourceControlChoice.feature`
- **Tests:** `Connectors/GitHubClientTests`, `Web/ConnectorWiringTests` (GitHub), `Web/RenamedSettingsTests`
- **Implementation:** `Factory.Connectors/GitHub/*`, `Factory.Connectors/Git/*`, `Factory.Core/FactoryMode.cs` (`SourceControlSystem`, `RepositoryOptions`), `Factory.Web/Hosting/RenamedSettings.cs`, `Factory.Core/Outbound/OutboundWriter.cs` (action names), migration `RenameBuildAgentExecutor`, `Factory.Web/Hosting/FactoryServiceCollectionExtensions.cs` (`AddFactoryConnectors`)

### User story

As a team, I want to say in the orchestrator's settings whether our repository lives on Bitbucket or on GitHub, so that the factory pushes branches, opens pull requests and posts review findings where our code is.

### Acceptance criteria

1. `Factory:SourceControl` names the system behind `ISourceControl` and the source mirror: `Bitbucket` (the default, REQ-015) or `GitHub`. Only the named system is configured, validated and wired; the other needs no settings.
2. With `GitHub`, `GitHubClient` implements `ISourceControl` against the GitHub REST API from `Factory:GitHub`: `BaseUrl` (default `https://api.github.com`; `https://HOSTNAME/api/v3` for Enterprise Server) and `GitUrl` (default `https://github.com`), both HTTPS only and checked at startup. `Factory:Repository:Owner` and `Factory:Repository:Name` are the owner and repository name.
3. Every REST call sends the token as bearer header, `Accept: application/vnd.github+json` (the diff: `application/vnd.github.diff`), a `User-Agent` and `X-GitHub-Api-Version` (`Factory:GitHub:ApiVersion`, default `2022-11-28`). Each call has a recorded-response test; `docs/api-notes.md` lists every endpoint with a link to its documentation.
4. A review finding on a line becomes a review comment on the added side (`RIGHT`) of the pull request's head commit; a general comment becomes a comment on the pull request's conversation. A merged pull request is `Merged`, a closed one that is not is `Declined`.
5. Branches are pushed and the mirror is fetched with the same git rules as for Bitbucket (REQ-015 AC4, REQ-021, ADR-0018); git sends the token as the password of Basic auth, the form GitHub documents for tokens over HTTPS. Only the configured system's token is guarded by the leak check (`GitHub`: `github-token`).
6. Demo mode is unchanged: it always uses the in-memory fake.
7. Names are vendor-neutral (ADR-0035): the repository is `Factory:Repository:Owner`/`Name` (Bitbucket project key and slug, or GitHub owner and name); the executor is `build-agent` (`BuildAgentExecutor`, `Factory:Executors:BuildAgent`); the health page says "Source control" and "Build server"; the review board posts "to the pull request". The old keys `Factory:BitbucketProjectKey`, `Factory:BitbucketRepositorySlug` and `Factory:Executors:TeamCity` stop the start with a message naming the new key, and planned runs on `teamcity` move to `build-agent` with the database migration.

### Business rules

- "Not found" is mapped as in REQ-015.
- New audit entries use vendor-neutral actions: `scm.push`, `scm.pull-request`, `scm.comment`, `build.trigger`, `build.cancel` (with `.failed` as before). Entries written before keep their old names (`bitbucket.*`, `teamcity.*`): the audit log is append-only and is never rewritten.

### Out of scope

- GitHub Issues instead of Jira: REQ-039 (`Factory:IssueTracker`). GitHub Actions instead of TeamCity is REQ-033.
- Choosing the system per run or in `factory/` (the connectors are wired once at start).
- GitHub App authentication (minting installation tokens); a token with the `Contents` and `Pull requests` permissions is stored as `github-token`.

### Open questions

- Unverified against a live GitHub (marked in `docs/api-notes.md`): the error body of a refused pull request (422) is read from `message` and `errors[].message`.
