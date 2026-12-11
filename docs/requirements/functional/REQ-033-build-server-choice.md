## REQ-033: Choosing the build server: TeamCity or GitHub Actions

- **Status:** Implemented
- **Milestone:** 10
- **Rationale:** A team on GitHub often has no TeamCity. The build-agent executor (REQ-014 AC2) should run its AI builds on GitHub Actions by configuration, with the same trust boundary (ADR-0035).
- **Gherkin:** `Acceptance/Features/BuildServerChoice.feature`
- **Tests:** `Connectors/GitHubActionsClientTests`, `Executors/GitHubActionsWorkflowTests`, `Executors/BuildAgentExecutorTests` (no token sent), `Web/ConnectorWiringTests` (GitHub Actions)
- **Implementation:** `Factory.Connectors/GitHub/GitHubActionsClient.cs`, `Factory.Connectors/GitHub/GitHubRest.cs`, `Factory.Executors/BuildAgent/BuildAgentExecutor.cs` (`SendCopilotToken`), `github-actions/factory-ai-run.yml`, `Factory.Web/Hosting/FactoryServiceCollectionExtensions.cs` (`AddFactoryConnectors`)

### User story

As a team, I want to say in the orchestrator's settings whether the agent's AI builds run on TeamCity or on GitHub Actions, so that we use the build system we already have.

### Acceptance criteria

1. `Factory:BuildServer` names the system behind `IBuildServer`: `TeamCity` (the default) or `GitHubActions`. Only the named system is configured, validated and wired; with `GitHubActions` no TeamCity setting is needed.
2. With `GitHubActions`, `GitHubActionsClient` implements `IBuildServer` against the GitHub REST API, with the URL, token (`github-token`) and API version of `Factory:GitHub`, on the repository `Factory:Repository`. A build is a workflow run; the build type is the workflow file name (default `factory-ai-run.yml`). Triggering dispatches the workflow on the base branch and returns the run id from the dispatch response; parameters become inputs with `.` replaced by `_`. `queued`, `requested`, `waiting` and `pending` are `Queued`, `in_progress` is `Running`, `completed` is `Finished`, succeeded only with conclusion `success`. Cancelling a finished run leaves it as it is.
3. Dispatch inputs are not secret, so the executor sends no password parameter on GitHub Actions and reads no Copilot token; the client refuses any password parameter. The workflow reads the Copilot token from the repository secret `COPILOT_GITHUB_TOKEN`, and only its agent step gets it.
4. Each artifact of a run is a zip; its files are listed as `<artifact name>/<path in the zip>`, expired artifacts are skipped, and a run's zips are downloaded once. The workflow uploads `factory-out/` as the artifact `factory-out`, so the executor reads the same paths as on TeamCity.
5. `github-actions/factory-ai-run.yml` is the workflow to copy into the product repository: `workflow_dispatch` with the inputs `factory_bundleUrl` and `factory_runId`, `permissions: contents: read`, a checkout that keeps no credentials, the bundle downloaded over HTTPS only, the shared agent script `agent/factory-ai-run.sh`, and the artifact upload even when a step failed. Tests check it against the executor's parameter names and artifact folder.
6. Each GitHub Actions call has a recorded-response test, and `docs/api-notes.md` lists every endpoint with a link to its documentation.

### Out of scope

- GitHub-hosted runners: they cannot reach an orchestrator on the company network, so the workflow asks for a self-hosted runner labelled `software-factory`.
- Running a workflow in another repository than `Factory:Repository`.

### Open questions

- Unverified against a live GitHub (marked in `docs/api-notes.md`): whether older API versions also answer a dispatch with the run id, and what the 409 of a cancel means.
