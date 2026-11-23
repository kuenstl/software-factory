# API notes

What was verified about each external API, where, and when. Code that relies
on anything not confirmed here is marked `// UNVERIFIED:` (AGENTS.md rule 2).
Verified on 2026-11-19 by reading the vendors' published documentation; no
customer system was reachable, so nothing here was tried against a live server.

## Sources

| System | Document (version) | Link |
| --- | --- | --- |
| Jira DC | OpenAPI spec, Jira Software Data Center 11.2.1 (includes the platform `/rest/api/2` resources) | https://developer.atlassian.com/server/jira/platform/jira_software_dc_11002_swagger.v3.json |
| Jira DC | REST reference 9.12.0 (examples of issue JSON) | https://docs.atlassian.com/software/jira/docs/api/REST/9.12.0/ |
| Jira DC | Personal access tokens | https://confluence.atlassian.com/enterprise/using-personal-access-tokens-1026032365.html |
| Bitbucket DC | OpenAPI spec, Bitbucket Data Center 10.5 | https://developer.atlassian.com/server/bitbucket/10.5.swagger.v3.json |
| Bitbucket DC | REST intro 10.5 | https://developer.atlassian.com/server/bitbucket/rest/v1005/intro/ |
| Bitbucket DC | HTTP access tokens (REST and git over HTTPS) | https://confluence.atlassian.com/bitbucketserver/http-access-tokens-939515499.html |
| TeamCity | REST API reference 2026.2: start builds, build details, finished builds (artifacts), authentication, Build/Files/File entities | https://www.jetbrains.com/help/teamcity/rest/start-and-cancel-builds.html, …/get-build-details.html, …/manage-finished-builds.html, …/teamcity-rest-api-documentation.html, …/build.html, …/files.html, …/file.html |
| git | 2.43 (installed): `GIT_CONFIG_COUNT`/`KEY_n`/`VALUE_n`, `--force-with-lease=<ref>:` with empty expectation | tried locally (see "git" below) |

## Jira Data Center — REST API 2 (`JiraClient`)

Auth: personal access token as `Authorization: Bearer <token>`, Jira 8.14 and
later ("you have to pass it as a bearer token in the Authorization header").

| Port method | Call | Verified | Documentation |
| --- | --- | --- | --- |
| `ListIssuesAsync` | `GET /rest/api/2/search?jql=…&startAt=…&maxResults=…&fields=…` → `{startAt, maxResults, total, issues[{id, key, fields}]}`; 400 on bad JQL. Paged until `startAt >= total`. | spec `search_1` | [9.12 #api/2/search-search](https://docs.atlassian.com/software/jira/docs/api/REST/9.12.0/#api/2/search-search) |
| `GetIssueAsync` | `GET /rest/api/2/issue/{key}?fields=…` → `{id, key, fields}`; 404 → `null` | spec `getIssue` | [9.12 #api/2/issue-getIssue](https://docs.atlassian.com/software/jira/docs/api/REST/9.12.0/#api/2/issue-getIssue) |
| `GetIssueAsync` (comments) | `GET /rest/api/2/issue/{key}/comment?startAt=…&maxResults=…` → `{startAt, maxResults, total, comments[CommentJsonBean]}` | spec `CommentsWithPaginationJsonBean` | [9.12 #api/2/issue-getComments](https://docs.atlassian.com/software/jira/docs/api/REST/9.12.0/#api/2/issue-getComments) |
| `AddCommentAsync` | `POST /rest/api/2/issue/{key}/comment` body `{"body": …}` → 201 `CommentJsonBean{id, author{name, displayName}, body, created}` | spec `addComment` | [9.12 #api/2/issue-addComment](https://docs.atlassian.com/software/jira/docs/api/REST/9.12.0/#api/2/issue-addComment) |
| `CreateSubTaskAsync` | `POST /rest/api/2/issue` body `{fields:{project:{key}, parent:{key}, summary, description, issuetype:{name}}}` → 201 `{id, key, self}`; then `GetIssueAsync(key)` | spec `createIssue` ("the issueType field must correspond to a sub-task issue type … you must provide a parent field … containing the id or key of the parent issue") | [9.12 #api/2/issue-createIssue](https://docs.atlassian.com/software/jira/docs/api/REST/9.12.0/#api/2/issue-createIssue) |

Field shapes used: `summary`, `description` (string), `status` (StatusJsonBean,
`name`), `issuetype` (IssueTypeJsonBean, `name`, `subtask`). Timestamps look
like `2012-07-06T18:30:00.000+0000` (CommentJsonBean example). Error bodies:
`{"errorMessages": [...], "errors": {field: message}}`.

Decisions and gaps:
- **Comments come from the comment resource**, not from `fields.comment`: the
  9.12 example shows `fields.comment` as an array, while Jira returns an object
  with `comments[]`; the comment resource's shape is defined in the spec.
- **UNVERIFIED:** the read shape of `fields.parent` (`{id, key}`) is not shown
  in the docs; `JiraClient` reads `parent.key`.
- **Acceptance criteria** are not a standard field. `Factory:Jira:AcceptanceCriteriaField`
  names a custom text field (one criterion per line; `*`, `-`, `#`, `1.` markers are stripped).
- The sub-task issue type name is configurable (`Factory:Jira:SubTaskIssueType`, default `Sub-task`).
- The search is `project = "KEY" ORDER BY key ASC`; the key must match
  `^[A-Z][A-Z0-9_]*$`, so nothing can be injected into the JQL.

## Bitbucket Data Center — REST API 1.0 (`/rest/api/latest`, `BitbucketClient`)

Auth: HTTP access token as `Authorization: Bearer <token>`. "In Git and API
calls, you can use the project and repository level token only with Bearer
authentication." Paging: `start`, `limit` (default 25) → `{values[], isLastPage, nextPageStart}`.
Errors: `{"errors": [{"message", "exceptionName", "context"}]}`.

| Port method | Call | Spec operation | Notes |
| --- | --- | --- | --- |
| `ListBranchesAsync` | `GET …/projects/{p}/repos/{r}/branches?orderBy=ALPHABETICAL&start&limit` → `values[{id: refs/heads/…, displayId, latestCommit}]` | `getBranches` | sorted ordinally client-side, like the fake |
| `ListPullRequestsAsync` | `GET …/pull-requests?state=OPEN&order=NEWEST&start&limit` | `getPage` | `state` defaults to OPEN, `order` to NEWEST; sent explicitly |
| `GetPullRequestAsync` | `GET …/pull-requests/{id}` → 404 → `null` | `get_2` | |
| `CreatePullRequestAsync` | `POST …/pull-requests` body `{title, description, fromRef:{id, repository:{slug, project:{key}}}, toRef:{…}}` → 201 | `create` | state enum `OPEN`, `MERGED`, `DECLINED` |
| `GetPullRequestDiffAsync` | `GET …/pull-requests/{id}.diff` → `text/plain` raw diff; 404 if missing | `streamRawDiff_2` | |
| `AddPullRequestCommentAsync` | `POST …/pull-requests/{id}/comments` body `{text}` or `{text, anchor:{path, line, lineType: ADDED, fileType: TO}}` → 201 `{id, text, author, createdDate}` | `createComment_2` | "if no diffType is provided and no fromHash/toHash pair is provided the diffType will be resolved to 'EFFECTIVE'"; `path` is a string in the documented example |

Gaps:
- **UNVERIFIED:** `createdDate` is typed int64 without a unit in the spec;
  epoch milliseconds are assumed (Bitbucket documents its other timestamps that way).
- The returned comment's `anchor` is not parsed; the client returns the anchor it sent.

### Pushing a branch (git over HTTPS, `GitCliPusher`)

Bitbucket's REST API cannot create a commit from a patch, so the orchestrator
pushes with git. Documented: clone URL `https://{host}/scm/{project}/{repo}.git`
and "Bearer Auth example for HTTP Git operations: `git clone -c http.extraHeader='Authorization: Bearer …'`".

- The header is passed as `GIT_CONFIG_COUNT=1`, `GIT_CONFIG_KEY_0=http.extraHeader`,
  `GIT_CONFIG_VALUE_0=Authorization: Bearer …` (equivalent to `-c`, but not
  visible in the process list); `GIT_TERMINAL_PROMPT=0`.
- Steps: `git init`, `git fetch --depth=1 <url> refs/heads/<base>`, `git checkout FETCH_HEAD`,
  `git apply --index`, `git commit`, `git push --force-with-lease=refs/heads/<branch>: <url> HEAD:refs/heads/<branch>`.
  An empty lease value means "the branch must not exist": an existing branch is refused (`stale info`), never overwritten.
- Tried locally with git 2.43 against a bare repository; requires git on the orchestrator VM.
- The project key is lower-cased in the clone URL, as in the documentation's example.

## TeamCity — REST API (`/app/rest`, JSON, `TeamCityClient`)

Auth: access token as `Authorization: Bearer <token>` ("The preferred way to
access REST API is by using the token-based HTTP authentication"). JSON needs
`Content-Type`/`Accept: application/json` (XML is the default).

| Port method | Call | Documentation |
| --- | --- | --- |
| `TriggerBuildAsync` | `POST /app/rest/buildQueue` body `{buildType:{id}, branchName, properties:{property:[{name, value}]}}` → Build | [start-and-cancel-builds](https://www.jetbrains.com/help/teamcity/rest/start-and-cancel-builds.html) |
| `GetBuildAsync` | `GET /app/rest/builds/id:{id}`, on 404 `GET /app/rest/buildQueue/id:{id}`; Build fields `id`, `buildTypeId`, `branchName`, `state` (queued/running/finished), `status` (SUCCESS/FAILURE/UNKNOWN), `statusText` | [get-build-details](https://www.jetbrains.com/help/teamcity/rest/get-build-details.html), [build](https://www.jetbrains.com/help/teamcity/rest/build.html) |
| `ListArtifactsAsync` | `GET /app/rest/builds/id:{id}/artifacts/children/{path}` → Files `{count, file[{name, fullName, size, content?, children?}]}`; folders (with `children`) are walked | [manage-finished-builds](https://www.jetbrains.com/help/teamcity/rest/manage-finished-builds.html), [files](https://www.jetbrains.com/help/teamcity/rest/files.html), [file](https://www.jetbrains.com/help/teamcity/rest/file.html) |
| `DownloadArtifactAsync` | `GET /app/rest/builds/id:{id}/artifacts/content/{path}` | [manage-finished-builds](https://www.jetbrains.com/help/teamcity/rest/manage-finished-builds.html) |

Notes for milestone 8:
- A queued build can carry a **password parameter**: `{"name": "env.password", "value": "…", "type": {"rawValue": "password"}}` (start-and-cancel-builds). This is how the Copilot token will be passed.
- No recursive artifact locator is documented; `ListArtifactsAsync` walks folders.
- **UNVERIFIED:** the status code for an unknown build configuration on `POST /app/rest/buildQueue`; 404 is mapped to `KeyNotFoundException`, anything else to `ConnectorException`.
- CSRF: the docs say CSRF tokens only affect integrations that enabled `rest.cors.origins`; the orchestrator does not use CORS.

Approval comment (milestone 5): the body is sent as plain text with Markdown
headings and bullets. Jira DC renders comments with its wiki renderer, so `#`
and `##` show as numbered/plain lines, not headings. UNVERIFIED how it reads in
the customer's Jira; converting to wiki markup (`h1.`, `*`) is a small change in
`RefinementDraft.JiraComment` once seen.

## Common behaviour (all clients)

- Base URLs come from `Factory:Jira|Bitbucket|TeamCity:BaseUrl`, must be absolute `https://` (checked at startup) and may contain a context path.
- Tokens come from `ISecretProvider` by name (`jira-token`, `bitbucket-token`, `teamcity-token`), added by `BearerTokenHandler` per request. Each client is registered with `RedactLoggedHeaders(_ => true)`, so `IHttpClientFactory`'s request logging never writes a header value.
- 404 → `null` for reads documented to return "nothing", `KeyNotFoundException` otherwise; other errors → `ConnectorException` with the server's messages, never a token.

## YamlDotNet (milestone 3)

`YamlDotNet` 18.1.0 (MIT, published 2026-06-26, targets net10.0), used only in
`FactoryConfigLoader`: `new DeserializerBuilder().WithNamingConvention(CamelCaseNamingConvention.Instance).Build().Deserialize<T>(text)`.
Checked by the tests: unknown keys throw `YamlException` (no `IgnoreUnmatchedProperties`),
and `YamlException.Start.Line` is 1-based (a syntax error on line 3 reports 3).

## GitHub Copilot SDK (milestone 4)

Package `GitHub.Copilot.SDK` **1.0.34** (MIT, nuget.org, project
https://github.com/github/copilot-sdk), net10.0 build, which drives the
**Copilot CLI runtime 1.0.112** over JSON-RPC (stdio). Verified from the
package's README and its XML API documentation, by compiling
`CopilotSdkRuntime` against it, and by one live run here (below).

| Used in `CopilotSdkRuntime` | What the package documents |
| --- | --- |
| `new CopilotClient(new CopilotClientOptions { Connection, GitHubToken, UseLoggedInUser })`, `StartAsync()` | `Connection = RuntimeConnection.ForStdio(path)` spawns a given CLI; `null` uses the bundled runtime. `GitHubToken` takes priority; `UseLoggedInUser` uses stored OAuth or `gh` auth. |
| `CreateSessionAsync(new SessionConfig { Model, WorkingDirectory, EnableSessionStore = false, OnPermissionRequest, Hooks })` | Members of `SessionConfigBase`. `OnPermissionRequest` is "called before each tool execution (file writes, shell commands, custom tools, etc.)". |
| Permission request union | `PermissionRequestShell` (`FullCommandText`, `Commands`, `PossibleUrls[].Url`, `PossiblePaths`), `PermissionRequestWrite` (`FileName`, `Diff`), `PermissionRequestRead` (`Path`), `PermissionRequestUrl` (`Url`), `PermissionRequestMcp`, and more kinds (memory, custom tool, hook, workflow, extension …), all mapped to "other" and denied. |
| `PermissionDecision.ApproveOnce()` / `.Reject(reason)` (`GitHub.Copilot.Rpc`, experimental `GHCP001`) | "Deny the request, optionally forwarding feedback to the LLM". |
| `SessionHooks.OnPreToolUse` → `PreToolUseHookOutput { PermissionDecision = "ask" }` | `"allow"`, `"deny"` or `"ask"` ("fall through to the normal permission" flow); used only to record tool starts. |
| `session.On<SessionEvent>`: `AssistantUsageEvent` (`Data.InputTokens`, `Data.OutputTokens`, `Data.Cost`), `AssistantMessageEvent` (`Data.Content`), `SessionErrorEvent` (`Data.ErrorType`, `Data.Message`), `SessionIdleEvent` | Event types listed in the README; usage fields in the XML docs. |
| `SendAsync(new MessageOptions { Prompt })`, `AbortAsync()` | "Abort the currently processing message in this session." |

Build: the package's MSBuild targets download the CLI runtime from
`github.com/github/copilot-cli/releases` and verify it against the release's
`SHA256SUMS.txt`. The factory sets `CopilotSkipCliDownload=true` by default so
builds and tests stay offline; `-p:CopilotSkipCliDownload=false` bundles the
runtime, or `Factory:Executors:CopilotSdk:CliPath` points at an installed CLI.

Live run in this environment (2026-11-20, `tools/Factory.CopilotCheck spike`,
runtime downloaded): client start, session creation with this configuration,
`SendAsync` and the error event all worked; the session failed only on
authentication: `SessionErrorEvent` with `ErrorType = "query"`, message
"Execution failed: InvalidArg, No GitHub OAuth token or Copilot HMAC key
provided". A run with a Copilot login is the manual check in
[copilot-executor.md](copilot-executor.md).

UNVERIFIED (need a logged-in run):
- that every built-in tool that touches files or the shell raises a permission request (tools that do not are not covered by the policy);
- that `AssistantUsageData.Cost` is the premium-request multiplier the budget should count;
- the built-in tool names (the docs name `bash`, `grep`, `str_replace_editor`, `apply_patch`); the factory does not depend on them.

## Copilot CLI (milestone 8, TeamCityExecutor)

**`@github/copilot` 1.0.112** (npm; the same runtime version as the SDK uses),
verified from `copilot --help`, `copilot help permissions` and
`copilot help environment`, run without a login:

| What | Verified |
| --- | --- |
| Headless run | `-p, --prompt <text>`: "Execute a prompt in non-interactive mode (exits after completion)" |
| Rules | `--allow-tool` / `--deny-tool` take `kind(argument)`: `shell(command:*?)` (dotnet, git, npm … match with their first subcommand: `shell(dotnet test)`, `shell(git push)`), `write(path?)`, `read(path?)` with globs, `url(domain-or-url?)`, `memory`, `<mcp-server>(tool?)`. "Deny rules win over every allow." Non-interactive mode denies what no rule allows. |
| Used flags | `--no-ask-user`, `--no-auto-update`, `--disable-builtin-mcps`, `--disallow-temp-dir`, `--secret-env-vars <vars>` (removed from shell and MCP environments), `--output-format json` (JSONL), `--usage-output-file <file>` (tokens per model), `--model <model>` |
| File access | "limited to the working directory and the system temp directory" (`--disallow-temp-dir` drops the temp directory) |
| Token | `COPILOT_GITHUB_TOKEN`, `GH_TOKEN`, `GITHUB_TOKEN` in that order of precedence |

The factory's tool patterns (`read`, `write`, `shell(<prefix>)`, `url`) are the
CLI's rule syntax, so they are passed as written (`CopilotCli.Arguments`);
`mcp` has no rule of its own: MCP servers are disabled instead.
**UNVERIFIED:** the JSON shape of the usage file (the help names input, output,
cache and reasoning tokens per model); `TeamCityExecutor.UsageTokens` sums every
number whose name ends in `tokens`, except totals. Reading the prompt from stdin
is documented only with `--fleet` ("combine with -i, -p, or piped stdin"), so the
prompt stays a `-p` argument (at most 100 KiB, below Linux's 128 KiB per argument).

## TeamCity Kotlin DSL (milestone 8)

Verified from the TeamCity docs (kotlin-dsl, typed-parameters,
configuring-build-parameters, configuring-general-settings, build-failure-conditions;
2025.11): `version = "2025.11"`, `project { buildType(X) }`,
`object X : BuildType({ id(..); name = ..; params { param(..); password(..) }; steps { script { scriptContent = .. } }; requirements { startsWith("teamcity.agent.jvm.os.name", ..) } })`,
`%parameter%` references, `env.` parameters become environment variables, artifact
rules `source => target`, and that password values are hidden "from the UI, build
logs, DSL code, and REST API response payload". The REST password parameter
(`type.rawValue = "password"`) is from the start-and-cancel-builds and
typed-parameters pages.
**UNVERIFIED** (the DSL API reference did not load): `vcs { root(DslContext.settingsRoot) }`,
`artifactRules`, `failureConditions { executionTimeoutMin }`, and a `password`
parameter with an empty default. They are on the checklist in `docs/teamcity.md`.

## Jira PAT expiry (milestone 9)

The PAT page documents `/rest/pat/latest/tokens` for creating and listing tokens.
It was not checked in detail, and Bitbucket and TeamCity have their own APIs, so
the health page uses the expiry dates operators record with `secrets set --expires`
instead (ADR-0017).

## ASP.NET Core hosting (milestone 9)

Verified by reflection on the installed assemblies and packages (.NET 10):

| What | Verified |
| --- | --- |
| Data Protection 10.0 (shared framework) | `DataProtectionProvider.Create(DirectoryInfo keyDirectory, Action<IDataProtectionBuilder> setupAction)`; `SetApplicationName(string)`; `ProtectKeysWithDpapiNG(string protectionDescriptorRule, DpapiNGProtectionDescriptorFlags flags)` (Windows only, `CA1416`); flags `None`, `NamedDescriptor`, `MachineKey`; `CreateProtector(string purpose, params string[] subPurposes)`, `Protect`/`Unprotect(string)`. A round trip works on Linux with an unencrypted key ring. |
| `Microsoft.AspNetCore.Authentication.Negotiate` 10.0.15 | `AddNegotiate()` on `AuthenticationBuilder`, `NegotiateDefaults.AuthenticationScheme`. The handler needs Kestrel ("requires a server that supports IConnectionItemsFeature like Kestrel"), so the tests host the app on Kestrel (`WebApplicationFactory.UseKestrel(Action<KestrelServerOptions>)`, `StartServer()`, Mvc.Testing 10.0.15). |
| `Microsoft.Extensions.Hosting.WindowsServices` 10.0.15 | `AddWindowsService(IServiceCollection, Action<WindowsServiceLifetimeOptions>)`, `WindowsServiceHelpers.IsWindowsService()`. |

**UNVERIFIED (needs a domain-joined Windows server):** that `IsInRole("DOMAIN\\Group")`
resolves nested groups with Negotiate on Windows, and Kerberos sign-in with the gMSA's
SPN. The health page and `docs/deploy-windows.md` step 6 check both. Group SIDs are
also accepted (`ClaimTypes.GroupSid`) in case name lookup is not available.

## GitHub (milestone 10, REQ-017)

Verified against GitHub's OpenAPI description (`@octokit/openapi` 24.0.0,
`generated/api.github.com.deref.json`, "GitHub's official OpenAPI spec"), the GraphQL
schema (`@octokit/graphql-schema` 15.26.1) and docs.github.com.

| Call | Endpoint |
| --- | --- |
| Headers | `Authorization: Bearer <token>`, `Accept: application/vnd.github+json`, `X-GitHub-Api-Version: 2026-03-10`, a `User-Agent` ("All API requests must include a valid User-Agent header") |
| Issue | `GET /repos/{owner}/{repo}/issues/{n}` (a pull request has `pull_request`); comments `GET …/issues/{n}/comments?per_page=100`, `POST …/issues/{n}/comments {body}` |
| Sub-issue | `POST /repos/{owner}/{repo}/issues {title, body, parent_issue_id}` (the parent's REST `id`); `POST …/sub_issues {sub_issue_id}` exists but is not needed |
| Board | GraphQL `organization|user(login).projectV2(number)`: `items(first, after){pageInfo{hasNextPage endCursor} nodes{id fieldValueByName(name){… on ProjectV2ItemFieldSingleSelectValue{name}} content{… on Issue{number title body state repository{nameWithOwner}}}}}`, `field(name){… on ProjectV2SingleSelectField{id options{id name}}}`; mutations `addProjectV2ItemById(input:{projectId, contentId})`, `updateProjectV2ItemFieldValue(input:{projectId, itemId, fieldId, value:{singleSelectOptionId}})` |
| Branches | `GET /repos/{owner}/{repo}/branches?per_page=100&page=` → `[{name, commit{sha}}]` |
| Pulls | `GET …/pulls?state=open&sort=created&direction=desc`, `GET …/pulls/{n}` (`head{ref,sha}`, `base{ref}`, `merged_at`), `POST …/pulls {title, body, head, base}`; the diff with `Accept: application/vnd.github.diff` |
| Comments | line: `POST …/pulls/{n}/comments {body, commit_id, path, line, side: RIGHT}` (required: body, commit_id, path); general: `POST …/issues/{n}/comments` |
| Dispatch | `POST …/actions/workflows/{file}/dispatches {ref, inputs, return_run_details: true}` → 200 `{workflow_run_id, run_url, html_url}` |
| Run | `GET …/actions/runs/{id}` → `status` (queued, in_progress, completed …), `conclusion` (success, failure, cancelled …) |
| Artifact | `GET …/actions/runs/{id}/artifacts?name=` → `artifacts[{id, name, expired}]`; `GET …/actions/artifacts/{id}/zip` → 302 to storage (followed without the token) |
| Delete branch | `DELETE …/git/refs/heads/{branch}` → 204 (422 when gone) |
| Git | the token as HTTP password ("enter it instead of your password when performing Git operations over HTTPS"); `x-access-token` as user for app installation tokens |
| Workflow | `workflow_dispatch.inputs`, `run-name`, `permissions`, `jobs.<id>.timeout-minutes`, `runs-on` with an expression, `vars` context; `actions/checkout@v6` inputs `ref`, `path`, `fetch-depth`, `persist-credentials` and `actions/upload-artifact@v4` inputs `name`, `path`, `if-no-files-found` from their `action.yml` |

**UNVERIFIED:** that `vars.FACTORY_RUNNER` is available in `runs-on` (the docs show
`inputs` there); the git user name for fine-grained personal access tokens; how
upload-artifact names the files of a folder (the executor accepts both
`patch.diff` and `factory-out/patch.diff`).
