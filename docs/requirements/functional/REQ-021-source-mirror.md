## REQ-021: Source mirror of the Bitbucket repository

- **Status:** Implemented
- **Milestone:** 9
- **Rationale:** Runs and reviews must start from the current code of the team's repository, without giving executors a token (ADR-0023, RISK-005).
- **Gherkin:** `Acceptance/Features/SourceMirror.feature`
- **Tests:** `Connectors/GitSourceMirrorTests`, `Connectors/WorkingTreeHoldsTests` (AC8), `Web/DemoSourceMirrorTests` (AC7), `Web/ConnectorWiringTests` (mirror)
- **Implementation:** `Factory.Connectors/Git/GitSourceMirror.cs`, `Factory.Connectors/Git/GitRunner.cs`, `Factory.Connectors/Git/WorkingTreeHolds.cs`, `Factory.Web/Hosting/DemoSourceMirror.cs`, `Factory.Web/Hosting/FactoryServiceCollectionExtensions.cs` (`AddFactoryConnectors`)

### User story

As a team, I want every night run to start from the current base branch in Bitbucket, so that agents work on our real code and their patches apply.

### Acceptance criteria

1. Outside demo mode the source mirror is a git working copy in `<DataDirectory>/mirror`, fetched from the configured Bitbucket repository's clone URL.
2. Before each run and each review the mirror fetches the base branch and returns its head commit; the working tree is checked out at that commit, and files that are not part of it are removed.
3. The fetch uses the orchestrator's Bitbucket token, passed to git through its environment only (as for pushing, REQ-015); git error output never shows the token.
4. A branch name that git would read as an option, or that git does not accept, is refused before git runs.
5. Git runs no hooks or fsmonitor the repository names (ADR-0017).
6. A fetch that fails ends the run as Failed with category infrastructure, naming the branch.
7. In demo mode the mirror is a copy of `Factory:SourceRepository` (samples/demo-repo), as before. It is built beside its folder and moved into place when complete, so a cancelled or failed build leaves no half-made mirror.
8. A reader of the working tree (the refinement agent, REQ-002 AC24) can hold the mirror: a refresh waits until every hold ends, and a new hold waits for a running refresh.

### Out of scope

- Several repositories per factory.
- Starting real mode (REQ-031).

### Open questions

- None.
