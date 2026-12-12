# Connectivity checks of the health page (REQ-008)

One read-only call per system, sent with the same client, token and headers as every other call
to it. Checked on 2026-12-12 against the vendors' published documentation (sources below); no
customer system was reachable, so the recorded responses in `tests/.../Connectors/Recorded` are
built from the documented shapes.

| System | Method | Call | Documentation |
| --- | --- | --- | --- |
| Jira DC | `JiraClient.CheckConnectionAsync` | `GET /rest/api/2/myself` → `UserBean` (`name`, `displayName`, …); 401 "if the current user is not authenticated". The spec marks the resource `x-experimental`; it has been in the REST API since Jira 5. | spec operation `getUser` (tag `myself`) |
| Bitbucket DC | `BitbucketClient.CheckRepositoryAsync` | `GET /rest/api/latest/projects/{projectKey}/repos/{repositorySlug}` → `RestRepository` (`slug`, `name`, `project.key`, …); 401 "insufficient permissions to see the specified repository", 404 "does not exist". Works with project and repository tokens, which have no user to ask about. | spec operation `getRepository` |
| TeamCity | `TeamCityClient.CheckBuildTypeAsync` | `GET /app/rest/buildTypes/id:{buildTypeId}?fields=id,name,paused` → BuildType (`id`, `name`, `paused`); `id` is a BuildTypeLocator dimension ("Build type id"). | [getBuildType](https://www.jetbrains.com/help/teamcity/rest/buildtypeapi.html), [BuildType](https://www.jetbrains.com/help/teamcity/rest/buildtype.html), [BuildTypeLocator](https://www.jetbrains.com/help/teamcity/rest/buildtypelocator.html) |
| GitHub | `GitHubConnection.CheckRepositoryAsync` | `GET /repos/{owner}/{repo}` ("Get a repository") → `full_name`, …; 200, 301, 403, 404. Used for the code repository and, with GitHub Issues, the issues' repository. | [repos](https://docs.github.com/en/rest/repos/repos#get-a-repository) |
| GitHub Actions | `GitHubConnection.CheckWorkflowAsync` | `GET /repos/{owner}/{repo}/actions/workflows/{workflow_id}` ("Get a workflow"): "You can replace `workflow_id` with the workflow file name"; needs "Actions" repository permission (read). `state` other than `active` (e.g. `disabled_manually`) fails the check. | [workflows](https://docs.github.com/en/rest/actions/workflows#get-a-workflow) |

The agents are not called: neither the Copilot CLI nor the Anthropic API has a documented call that
costs nothing. The check reuses `AgentDetection` (REQ-017 AC5.3): the tool on the PATH or at the
configured path, its `--version`, and for the Claude CLI `claude auth status`.

Token expiry is not read from the systems (ADR-0077). For the record: Jira DC lists the user's
personal access tokens at `/rest/pat/latest/tokens` and TeamCity the current user's tokens at
`/app/rest/users/current/tokens`, but neither names the token of the request.

## Sources

| System | Document (version) | Link |
| --- | --- | --- |
| Jira DC | OpenAPI spec, Jira Software Data Center 11.2.1 | https://developer.atlassian.com/server/jira/platform/jira_software_dc_11002_swagger.v3.json |
| Bitbucket DC | OpenAPI spec, Bitbucket Data Center 10.5 | https://developer.atlassian.com/server/bitbucket/10.5.swagger.v3.json |
| TeamCity | REST API reference 2026.2 | https://www.jetbrains.com/help/teamcity/rest/buildtypeapi.html |
| GitHub | REST API (version 2026-03-10) | https://docs.github.com/en/rest/repos/repos, https://docs.github.com/en/rest/actions/workflows |
