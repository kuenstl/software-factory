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
| GitHub | REST API (version 2026-03-10): branches, pulls, pull review comments, issue comments, authentication, getting started (User-Agent, media types), pagination | https://docs.github.com/en/rest/branches/branches, …/rest/pulls/pulls, …/rest/pulls/comments, …/rest/issues/comments, …/rest/authentication/authenticating-to-the-rest-api, …/rest/using-the-rest-api/getting-started-with-the-rest-api, …/rest/using-the-rest-api/using-pagination-in-the-rest-api |
| GitHub | Enterprise Server REST quickstart (`http(s)://HOSTNAME/api/v3`) | https://docs.github.com/en/enterprise-server@latest/rest/quickstart |
| GitHub | Tokens over git HTTPS: personal access tokens, GitHub App installation tokens | https://docs.github.com/en/authentication/keeping-your-account-and-data-secure/managing-your-personal-access-tokens#using-a-personal-access-token-on-the-command-line, https://docs.github.com/en/apps/creating-github-apps/authenticating-with-a-github-app/authenticating-as-a-github-app-installation |
| GitHub | Actions REST API (version 2026-03-10): workflow dispatch, workflow runs, artifacts | https://docs.github.com/en/rest/actions/workflows#create-a-workflow-dispatch-event, …/rest/actions/workflow-runs, …/rest/actions/artifacts |
| GitHub | Workflow syntax (`workflow_dispatch` inputs, `permissions`), actions/upload-artifact README | https://docs.github.com/en/actions/writing-workflows/workflow-syntax-for-github-actions, https://github.com/actions/upload-artifact |
| .NET | `SocketsHttpHandler` redirect handling (`RedirectHandler.cs`) | https://github.com/dotnet/runtime/blob/main/src/libraries/System.Net.Http/src/System/Net/Http/SocketsHttpHandler/RedirectHandler.cs |
| .NET | XML docs of `Microsoft.AspNetCore.Authentication.Negotiate` and `Microsoft.Extensions.Hosting.WindowsServices` 10.0.15, `Microsoft.AspNetCore.App.Ref` 10.0.15 (server hosting) | NuGet packages and the SDK's reference packs (see "Server hosting on Windows") |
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
| `CreateIssueAsync` (REQ-037) | `POST /rest/api/2/issue` body `{fields:{project:{key}, summary, description, issuetype:{name}}}` → 201 `{id, key, self}`; then `GetIssueAsync(key)` | spec `createIssue`, the same call without `parent` | [9.12 #api/2/issue-createIssue](https://docs.atlassian.com/software/jira/docs/api/REST/9.12.0/#api/2/issue-createIssue) |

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
- The sub-task issue type name is configurable (`Factory:Jira:SubTaskIssueType`, default `Sub-task`);
  so is the type of a new feature's issue (`Factory:Jira:FeatureIssueType`, default `Story`). The
  project key is checked against `^[A-Z][A-Z0-9_]*$` before the create call.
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

### Keeping the source mirror (git over HTTPS, `GitSourceMirror`, REQ-021)

Same clone URL and token header as pushing. Every git call of `GitRunner` (pusher and
mirror) adds `-c core.hooksPath=/dev/null -c core.fsmonitor=false --no-replace-objects` (ADR-0017).

- Steps per refresh: `git init` (once), `git fetch --prune --no-tags <url> +refs/heads/<base>:refs/heads/<base>`,
  `git rev-parse --verify refs/heads/<base>^{commit}`, `git checkout --force --detach <commit>`, `git clean -d --force -x`.
  The working tree stays detached, so git allows the fetch to update `refs/heads/<base>`.
- Tried locally with git 2.43 against a bare repository (`GitSourceMirrorTests`).

## GitHub — REST API (`GitHubClient`, REQ-032)

Read on 2026-12-09 from docs.github.com; not tried against a live GitHub.
Base URL `https://api.github.com`, Enterprise Server `https://HOSTNAME/api/v3`.
Auth: "In most cases, you can use `Authorization: Bearer` or `Authorization: token` to pass a token";
the client sends Bearer. Every request carries `Accept: application/vnd.github+json`,
`X-GitHub-Api-Version` and `User-Agent: software-factory` ("All API requests must include a valid
`User-Agent` header. Requests with no `User-Agent` header will be rejected."). The client sends
`X-GitHub-Api-Version: 2026-03-10`, the version the docs were read for (configurable,
`Factory:GitHub:ApiVersion`, e.g. for an Enterprise Server release that does not know it).
Paging: `per_page` (max 100) and `page` (from 1); the client reads until a page is shorter than
`per_page` instead of following the `Link` header.

| Port method | Call | Notes |
| --- | --- | --- |
| `ListBranchesAsync` | `GET /repos/{owner}/{repo}/branches?per_page&page` → `[{name, commit:{sha}}]` | sorted ordinally client-side, like the fake |
| `ListPullRequestsAsync` | `GET /repos/{o}/{r}/pulls?state=open&sort=created&direction=desc&per_page&page` | |
| `GetPullRequestAsync` | `GET /repos/{o}/{r}/pulls/{n}` → `{number, title, body?, state: open\|closed, merged_at?, head:{ref, sha}, base:{ref}, user:{login}, created_at}`; 404 → `null` | `closed` with `merged_at` → `Merged`, without → `Declined` |
| `CreatePullRequestAsync` | `POST /repos/{o}/{r}/pulls` body `{title, body, head, base}` → 201 | 422 "Validation failed" |
| `GetPullRequestDiffAsync` | `GET /repos/{o}/{r}/pulls/{n}` with `Accept: application/vnd.github.diff` | the documented diff media type of "Get a pull request" |
| `AddPullRequestCommentAsync` (line) | `GET …/pulls/{n}` for `head.sha`, then `POST /repos/{o}/{r}/pulls/{n}/comments` body `{body, commit_id, path, line, side: RIGHT}` → 201 `{id, body, user, created_at}` | `RIGHT` is additions or context; "Not using the latest commit SHA may render your comment outdated" |
| `AddPullRequestCommentAsync` (general) | `POST /repos/{o}/{r}/issues/{n}/comments` body `{body}` → 201 | "Every pull request is an issue"; the review comments page points here for timeline comments |

Pushing and the mirror use the same git steps as Bitbucket (`GitCliPusher`, `GitSourceMirror`),
clone URL `{GitUrl}/{owner}/{repo}.git`. The docs only show the token as the HTTP password
("you can enter it instead of your password when performing Git operations over HTTPS"; for
installation tokens `https://x-access-token:TOKEN@github.com/owner/repo.git`, and "the username is not
used to authenticate you" for personal access tokens), never Bearer for git. So git sends
`Authorization: Basic base64(x-access-token:<token>)` through `http.<remote>.extraHeader`,
the same header a username and password in the URL would produce, without the token in the URL.

Gaps:
- **UNVERIFIED:** the error body. The docs show no schema; the client reads `message` and
  `errors[].message` (`error-422.json` is built on that assumption).
- **UNVERIFIED:** git over HTTPS with the Basic header against a live GitHub; it is the documented
  user name/password pair in header form.
- The token needs the `Contents` (read and write) and `Pull requests` (read and write) permissions,
  and `Issues` (read) to add GitHub issues as refinement context (REQ-037).

### GitHub issues as refinement context (`GitHubIssuesClient`, REQ-037)

Read on 2026-12-10 from docs.github.com (`rest/issues/issues#get-an-issue`,
`rest/issues/comments#list-issue-comments`, API version 2026-03-10); not tried against a live GitHub.
Same base URL, headers and token as `GitHubClient`; registered only when GitHub is the source
control or the build server.

| Port method | Call | Notes |
| --- | --- | --- |
| `GetIssueAsync` | `GET /repos/{o}/{r}/issues/{n}` → `{number, title, body?, state, user, created_at, pull_request?}`; 404 → `null` | "GitHub's REST API considers every pull request an issue"; `body` is "string or null" |
| `GetIssueAsync` (comments) | `GET /repos/{o}/{r}/issues/{n}/comments?per_page&page` → `[{id, body, user?, created_at}]` | "Issue comments are ordered by ascending ID"; `per_page` max 100; paged like the other lists |

Gaps:
- **UNVERIFIED:** the status codes of "Get an issue" (301 for a transferred issue, 410 for a deleted
  one) come from a summary of the page, not its verbatim text. 410 is read as an error.
- **UNVERIFIED:** the fine-grained permission (`Issues`, read) is not stated on these pages.

### GitHub Issues as the issue tracker (`GitHubIssueTracker`, REQ-039, ADR-0055)

Read on 2026-12-11 from docs.github.com (`rest/issues/issues`: list repository issues, get an issue,
create an issue; `rest/issues/comments`: list and create issue comments; API version 2026-03-10);
not tried against a live GitHub. Same base URL, headers and token as `GitHubClient`; the repository
is `Factory:IssueRepository` (empty: `Factory:Repository`).

| Port method | Call | Notes |
| --- | --- | --- |
| `ListIssuesAsync` | `GET /repos/{o}/{r}/issues?state=all&sort=created&direction=asc&per_page&page` → `[{id, number, title, body?, state, type?{name}, labels[], parent_issue_url?, pull_request?}]` | `state` "Can be one of: open, closed, all" (default `open`); pull requests are in the list and carry `pull_request`: dropped. `labels` items are "string" or an object with `name`. Paged until a page is short. |
| `GetIssueAsync` | `GET /repos/{o}/{r}/issues/{n}` and its comments (as REQ-037 above) | A pull request answers too: read as "no such issue". |
| `AddCommentAsync` | `POST /repos/{o}/{r}/issues/{n}/comments` `{body}` → 201 | 404 → `KeyNotFoundException`. |
| `CreateSubTaskAsync` | `GET /repos/{o}/{r}/issues/{parent}` for its `id`, then `POST /repos/{o}/{r}/issues` `{title, body, parent_issue_id}` → 201 | `parent_issue_id`: "The ID of the parent issue to attach this issue to", the `id`, not the number. |
| `CreateIssueAsync` | `POST /repos/{o}/{r}/issues` `{title, body}` → 201 | Only for this tracker's own `owner/name`. |

Gaps:
- **UNVERIFIED:** `parent_issue_url` is documented only as `string<uri>`; the parent's number is read
  from its last path segment (`…/repos/{o}/{r}/issues/{n}`), and a URL of another repository gives no parent.
- **UNVERIFIED:** the issue `type` field needs issue types to be set up for the organization;
  without it the type falls back to `Bug` for a `bug` label, else empty.
- The fine-grained permission is `Issues` (read and write), as for REQ-037 above.
- Acceptance criteria (REQ-039 AC4) are read from the `body` Markdown, not from an API field: the list items under the configured heading.

### The GitHub CLI's token (`GhCliSecretProvider`, REQ-039, ADR-0056)

`gh auth token [--hostname HOST] [--user USER]` "outputs the authentication token for an account on a
given GitHub host" (`gh auth token --help`, GitHub CLI; checked on the installed CLI on 2026-12-11).
The factory runs it without a shell, with `GH_PROMPT_DISABLED=1` and a 10 s limit, and takes a
non-zero exit or an answer with white space as "no sign-in".
- **UNVERIFIED:** that the OAuth token `gh auth login` stores is accepted for REST calls and as the
  password of git over HTTPS as a personal access token is (not tried against a live GitHub).

## GitHub Actions — REST API (`GitHubActionsClient`, REQ-033)

Read on 2026-12-09 from docs.github.com; not tried against a live GitHub. Same base URL, token,
headers and API version as `GitHubClient` (above); the repository is `Factory:Repository`.

| Port method | Call | Notes |
| --- | --- | --- |
| `TriggerBuildAsync` | `POST /repos/{o}/{r}/actions/workflows/{workflow}/dispatches` body `{ref, inputs}` → 200 `{workflow_run_id, run_url, html_url}` | "You can also pass the workflow file name as a string"; "The maximum number of properties is 25"; a 204 or empty body is refused naming `ApiVersion` |
| `GetBuildAsync` | `GET /repos/{o}/{r}/actions/runs/{id}` → `{id, status, conclusion, head_branch, path}`; 404 → `null` | the schema gives no enum; the values come from the `status` filter of "List workflow runs" |
| `CancelBuildAsync` | `GetBuildAsync` first; unless `completed`, `POST /repos/{o}/{r}/actions/runs/{id}/cancel` → 202 | no comment field; 409 is documented without a reason (→ `ConnectorException`) |
| `ListArtifactsAsync` | `GET /repos/{o}/{r}/actions/runs/{id}/artifacts?per_page&page` → `{total_count, artifacts[{id, name, expired}]}`, then each zip | expired artifacts are skipped |
| `DownloadArtifactAsync` | `GET /repos/{o}/{r}/actions/artifacts/{id}/zip` → 302 to a URL that "expires after 1 minute" | from the zips read by `ListArtifactsAsync`, cached for the last run |

- Input ids: the docs read do not state the allowed characters. The client replaces `.` with `_`
  (`factory_bundleUrl`), which is safe.
- The redirect of an artifact download is followed by `HttpClient`. `SocketsHttpHandler` clears the
  token on every redirect it follows ("// Clear the authorization headers." then
  `request.Headers.Authorization = null;` in `RedirectHandler.SendAsync`), so the token never reaches
  the storage host.
- `workflow_dispatch` "only receives events when the workflow file is on the default branch"; the
  executor dispatches on `Factory:BaseBranch`.
- upload-artifact: for a single folder (`path: factory-out/`) the README does not spell out the zip
  layout; the folder's files are assumed at the zip's root (the least common ancestor rule for
  several paths), giving `factory-out/patch.diff`.
- `permissions`: "If you specify the access for any of these permissions, all of those that are not
  specified are set to `none`", so `contents: read` is the job token's only permission.
- **UNVERIFIED:** whether older API versions (e.g. `2022-11-28`) also return the run id from a dispatch;
  the zip layout of a single-folder upload; the token permissions a fine-grained token needs (the
  endpoint pages name only the classic `repo` scope).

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
| `CancelBuildAsync` | `GetBuildAsync` first; queued: `POST /app/rest/buildQueue/id:{id}`, running: `POST /app/rest/builds/id:{id}`, body BuildCancelRequest `{comment, readdIntoQueue: false}` ("Builds that are still queued can be only aborted"); a finished build is left alone | [start-and-cancel-builds](https://www.jetbrains.com/help/teamcity/rest/start-and-cancel-builds.html), [buildcancelrequest](https://www.jetbrains.com/help/teamcity/rest/buildcancelrequest.html) |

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
The visible feature files (REQ-038) follow the spec, each in a `{code}` … `{code}`
block, the wiki renderer's preformatted block ([Jira text formatting notation](https://jira.atlassian.com/secure/WikiRendererHelpAction.jspa?section=all)); UNVERIFIED in the customer's Jira, like the headings.

## Common behaviour (all clients)

- Base URLs come from `Factory:Jira|Bitbucket|GitHub|TeamCity:BaseUrl`, must be absolute `https://` (checked at startup) and may contain a context path.
- Tokens come from `ISecretProvider` by name (`jira-token`, `bitbucket-token` or `github-token`, `teamcity-token`), added by `BearerTokenHandler` per request. Each client is registered with `RedactLoggedHeaders(_ => true)`, so `IHttpClientFactory`'s request logging never writes a header value.
- 404 → `null` for reads documented to return "nothing", `KeyNotFoundException` otherwise; other errors → `ConnectorException` with the server's messages, never a token.

## coverlet.collector (coverage gate, ADR-0029)

`coverlet.collector` 10.1.0 (MIT), replacing `coverlet.msbuild` 10.1.0 (ADR-0024). Checked against
coverlet's [VSTestIntegration.md](https://github.com/coverlet-coverage/coverlet/blob/master/Documentation/VSTestIntegration.md)
and [KnownIssues.md](https://github.com/coverlet-coverage/coverlet/blob/master/Documentation/KnownIssues.md).
The data collector is `friendlyName="XPlat code coverage"`. Its runsettings `Configuration` takes
`Format`, `Include` (`[assembly]type`), `ExcludeByFile` (globs) and `ExcludeByAttribute`, comma-separated.
It writes `coverage.cobertura.xml` into a new GUID folder under the results directory and has no
threshold validation. KnownIssues "VSTest stops process execution early" names the collector as the fix
for msbuild losing a module's hits when VSTest kills the test host.

The VSTest MSBuild properties come from the SDK's `Microsoft.TestPlatform.targets` (.NET SDK 10.0.115):
`VSTestCollect`, `VSTestSetting` (defaults to `RunSettingsFilePath`) and `VSTestResultsDirectory`.
Tried locally: the full suite measures 95.47% line / 87.28% branch with every module present, and a
filtered run fails with "The total line coverage 1.4% is below the specified 94%".

## ASP.NET Core hosting of the web UI (ADR-0028)

Checked against the ASP.NET Core 10 reference docs (learn.microsoft.com, `Microsoft.AspNetCore.Builder`
and `Microsoft.Extensions.DependencyInjection`) and compiled with warnings as errors:
`IServiceCollection.AddProblemDetails()` with `IApplicationBuilder.UseExceptionHandler()` (no path)
writes an unhandled exception as problem details; `UseStaticFiles(StaticFileOptions)` with
`FileProvider` and no `RequestPath` serves the built UI at the root; the route
`/{**path:nonfile}` is a catch-all that skips paths with a file extension, and literal
routes (`/api/...`, `/healthz`, the bundle links) take precedence over it. Tried in the web tests
(`Web/WebUiTests`): an unknown `/api` path is 404, not `index.html`.

bUnit (ADR-0025) left with the Blazor pages.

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
| `CopilotClientOptions.Environment` (set to `ChildEnvironment.Current()`, ADR-0017) | "Gets or sets runtime environment values, replacing the inherited environment for child processes." Unsupported with `RuntimeConnection.ForInProcess()`; cannot be combined with `ChildProcessRuntimeConnection.Environment` (both throw `ArgumentException`). The default connection is stdio, a child process. Compiles with a `Dictionary<string, string>`. |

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
- the built-in tool names (the docs name `bash`, `grep`, `str_replace_editor`, `apply_patch`); the factory does not depend on them;
- that the runtime passes its (replaced) environment on to the agent's shell commands unchanged.

## Anthropic C# SDK (Claude executor, ADR-0039)

Package `Anthropic` **13.19.0** (Apache-2.0, nuget.org, repository
https://github.com/anthropics/anthropic-sdk-csharp), net9.0 build used by the
net10.0 projects. Verified from the package's XML API documentation, the Claude API
reference for C#, by compiling `ClaudeRuntime` against it, and by its tests, which
send real SDK requests to a recorded `HttpMessageHandler` (`RecordedClaude`).

| Used in `ClaudeRuntime` | What the package documents |
| --- | --- |
| `new AnthropicClient { ApiKey, HttpClient, BaseUrl }` (`Anthropic.Core.ClientOptions`) | `ApiKey` is "sent as `Authorization: Bearer`" (confirmed by the tests; not `x-api-key`). "The one you pass is used and no credential is read from the environment": with the stored key set, the SDK's own lookup (`ANTHROPIC_API_KEY`, `ANTHROPIC_AUTH_TOKEN`, an `ant auth login` profile) never applies. |
| `client.Beta.Messages.Create(MessageCreateParams, CancellationToken)` (`Anthropic.Models.Beta.Messages`) | The beta endpoint, needed for `Fallbacks`; returns `BetaMessage` (`Content`, `StopReason`, `StopDetails`, `Usage`). |
| `Fallbacks = new Default()`, `Betas = ["server-side-fallback-2026-07-01"]` | "The string `default` requests the requested model's server-defined default fallback configuration. On a model that doesn't support fallbacks, the request runs on the requested model alone." |
| `CacheControl = new BetaCacheControlEphemeral()` | Top-level automatic prompt caching (wire `cache_control: {type: "ephemeral"}`). |
| `OutputConfig = new BetaOutputConfig { Effort = Effort.High }` | `output_config.effort`: `low`, `medium`, `high`, `xhigh`, `max`. |
| `BetaTool { Name, Description, InputSchema = { Properties, Required } }` in `Tools` | Client tools with a JSON schema; `InputSchema.Type` is set to `object` by the SDK. |
| `BetaContentBlock.TryPickText`, `TryPickToolUse` → `BetaToolUseBlock { ID, Name, Input }` | `Input` is `IReadOnlyDictionary<string, JsonElement>`; the model's values are read only when they have the expected JSON type. |
| `new BetaContentBlockParam(block.Json)` | The documented way to send a response block back unchanged (keeps thinking and fallback blocks). |
| `BetaToolResultBlockParam { ToolUseID, Content, IsError }` | One result for every `tool_use` block, all in one user message. |
| `BetaUsage.InputTokens`, `OutputTokens`, `CacheCreationInputTokens`, `CacheReadInputTokens` | `InputTokens` excludes the cached part. The budget counts input, cache-write and output tokens; cache reads are left out (ADR-0039). |
| Stop reasons `end_turn`, `tool_use`, `max_tokens`, `pause_turn`, `refusal` (with `StopDetails.Category`, `Explanation`) | `StopDetails` is set only for `refusal`. `pause_turn` comes only with server tools. Current models refuse a request that ends with an assistant message (prefill) and an assistant message without content, so the runtime sends neither. |

Model ids: `claude-opus-5-5` (default), `claude-sonnet-5-5`, `claude-haiku-5-5`; on these
models thinking is adaptive by default and a forced `tool_choice` is refused, so the
runtime sends neither.

UNVERIFIED (need a run with an API key):
- that the live API accepts this exact request (beta header, `fallbacks`, effort, caching, five tools) for each configured model;
- how many tokens a typical ACME-101 run spends, to size `Budget.MaxTokens` for Claude.

## Copilot CLI (milestone 8, BuildAgentExecutor)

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
cache and reasoning tokens per model); `BuildAgentExecutor.UsageTokens` sums every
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
`vcs { cleanCheckout = true }` is verified from the DSL reference (VcsSettings: "If true, all files in
build's working directory will be deleted before the build is started"; ADR-0018).
**UNVERIFIED** (the DSL API reference did not load): `vcs { root(DslContext.settingsRoot) }`,
`artifactRules`, `failureConditions { executionTimeoutMin }`, and a `password`
parameter with an empty default. They are on the checklist in `docs/teamcity.md`.

## Jira PAT expiry (for milestone 9)

The PAT page documents `/rest/pat/latest/tokens` for creating and listing tokens; the health page's expiry warning can build on it. Not yet checked in detail.

## Git isolation (ADR-0018)

Every git the factory starts runs with `GIT_CONFIG_GLOBAL=/dev/null` (`NUL` on Windows),
`GIT_CONFIG_NOSYSTEM=1`, `GIT_TERMINAL_PROMPT=0`, `-c core.hooksPath=/dev/null`,
`-c core.fsmonitor=false` and `--no-replace-objects`, and without inherited `GIT_CONFIG_*`,
`GIT_DIR`, `GIT_WORK_TREE` and similar variables (git-config(1) "ENVIRONMENT", git(1)).
`GIT_CONFIG_GLOBAL` and `GIT_CONFIG_NOSYSTEM` replace the global and system files; they need
git 2.32 (RISK-009). Pushes add `-c http.followRedirects=false`, `-c protocol.allow=never`,
`-c protocol.https.allow=always`, `-c protocol.file.allow=always` and the header as
`http.<remote>.extraHeader` (git-config(1) `http.<url>.*`, `protocol.<name>.allow`), and
`--no-verify` on commit and push.

## Copilot SDK token (RISK-008)

GitHub's Copilot SDK documentation says the explicit `GitHubToken` "is passed to the CLI server via
environment variable" (Java client reference). **UNVERIFIED** for GitHub.Copilot.SDK 1.0.34: whether
the CLI then hides it from the agent's shell commands, and whether `RuntimeConnection.ForStdio` takes
extra CLI arguments such as `--secret-env-vars` (the GitHub docs README could not be fetched here).

## Server-Sent Events (REQ-030, ADR-0032)

Checked against the ASP.NET Core 10 reference assemblies installed with the SDK
(`Microsoft.AspNetCore.App.Ref` 10.0.x, `Microsoft.AspNetCore.Http.Results.xml`) and compiled with
warnings as errors: `TypedResults.ServerSentEvents<T>(IAsyncEnumerable<SseItem<T>>)` writes
`text/event-stream`, one event per item with `SseItem<T>.EventType` as `event:`; a `string` data is
written as is, not as JSON. `System.Net.ServerSentEvents.SseItem<T>` and `SseParser.Create(stream)`
come with .NET 10 (`System.Net.ServerSentEvents.xml`); the acceptance steps read the stream with the
parser. EF Core's `SaveChangesInterceptor` (`SavingChanges[Async]`, `SavedChanges[Async]`,
`SaveChangesFailed[Async]`, `SaveChangesCanceled[Async]`) is registered with
`DbContextOptionsBuilder.AddInterceptors`; tried in `Web/ChangeFeedInterceptorTests`.

The UI reads the stream with `fetch` and `ReadableStream.getReader()` (WHATWG Streams, in every
supported browser and Node 22), not `EventSource`, which cannot send an `Authorization` header.

## Server hosting on Windows (REQ-018, ADR-0037)

Checked on 2026-12-09 against the XML documentation in the packages and reference assemblies,
because learn.microsoft.com was not reachable from the build environment; compiled with
warnings as errors and, where Linux allows, tried in `Web/ServerHostingTests`.

| Call | Source | Notes |
| --- | --- | --- |
| `AuthenticationBuilder.AddNegotiate()` | `Microsoft.AspNetCore.Authentication.Negotiate` 10.0.15 | "Negotiate (also known as Windows, Kerberos, or NTLM) authentication"; `EnableLdap` "should only be used on Linux". Tried: the handler answers every request itself and throws `NotSupportedException` without Kestrel's `IConnectionItemsFeature`, so TestServer tests remove the scheme. |
| `IServiceCollection.AddWindowsService(Action<WindowsServiceLifetimeOptions>)`, `WindowsServiceHelpers.IsWindowsService()` | `Microsoft.Extensions.Hosting.WindowsServices` 10.0.15 | "context aware and will only activate if it detects the process is running as a Windows Service"; it does not set the content root, so `Program.cs` sets it to `AppContext.BaseDirectory` for a service. |
| `KestrelServerOptions.ListenAnyIP(int, Action<ListenOptions>)`, `ListenOptions.UseHttps(X509Certificate2)`, `HttpProtocols.Http1` | `Microsoft.AspNetCore.Server.Kestrel.Core.xml` (App.Ref 10.0.15) | Tried with a self-signed certificate: HTTPS answers, plain HTTP on the same port does not. |
| `AuthorizationPolicyBuilder.RequireRole(params string[])` | `Microsoft.AspNetCore.Authorization.xml` | with `WindowsPrincipal.IsInRole(string)`: "belongs to the Windows user group with the specified name" (`System.Security.Principal.Windows.xml`). |
| `IDataProtectionBuilder.ProtectKeysWithDpapiNG(string, DpapiNGProtectionDescriptorFlags)` | `Microsoft.AspNetCore.DataProtection.xml` | Windows 8 / Server 2012 and later; the parameterless overload protects for "the current Windows user account". |
| `X509Store`, `X509Certificate2Collection.Find(FindByThumbprint, …)` | .NET 10 BCL | tried in `CurrentUser\My` on Linux. |

**UNVERIFIED** (to be tried on a Windows Server in a domain, see `docs/setup-windows-server.md`):
- that Negotiate does not work over HTTP/2, the reason the endpoint offers HTTP/1.1 only;
- the `SID=… OR SID=…` syntax of DPAPI-NG protection descriptors;
- `sc.exe config <service> obj= <domain>\<gmsa>$` without `password=` for a gMSA, and that it grants "Log on as a service";
- `sc.exe failure <service> reset= … actions= restart/60000/…`;
- `New-Service`, `New-NetFirewallRule`/`Remove-NetFirewallRule -DisplayName`, `icacls … /inheritance:r /grant:r *<SID>:(OI)(CI)F` as used in `deploy/windows-server/install.ps1`; both scripts parse in PowerShell 7.4.

## Tauri 2 (desktop app, REQ-017, ADR-0038)

Checked on 2026-12-09 against the sources of the crates as published on crates.io
(`tauri` 2.13.0, `tauri-build` 2.8.0, `tauri-utils` 2.11.0, `tauri-plugin-single-instance` 2.5.5)
and the CLI `@tauri-apps/cli` 2.13.0 (npm); v2.tauri.app was not reachable. Built on Ubuntu 24.04
and run from the .deb under Xvfb; Windows is built and tested in CI only.

| Call or setting | Where in the source | Tried |
| --- | --- | --- |
| `TrayIconBuilder::with_id`, `.menu`, `.tooltip`, `.icon`, `.on_menu_event`, `.build`; `AppHandle::tray_by_id`, `TrayIcon::set_tooltip` | `tauri/src/tray/mod.rs`, `app.rs` (feature `tray-icon`) | compiled; no tray host in the container |
| `MenuItem::with_id(manager, id, text, enabled, accelerator)`, `set_enabled`; `Menu::with_items` | `tauri/src/menu/normal.rs`, `menu/menu.rs` | compiled |
| `WebviewWindowBuilder::new(manager, label, WebviewUrl::App(..))`, `.title`, `.inner_size`, `.build`; `WebviewWindow::navigate(Url)`, `url()`, `eval`, `show`, `unminimize`, `set_focus`, `close` | `tauri/src/webview/webview_window.rs` | yes: the start page, then the UI with the token |
| `RunEvent::ExitRequested { code, api }`, `ExitRequestApi::prevent_exit`; `AppHandle::exit` | `tauri/src/app.rs` ("`None` when the exit is requested by user interaction") | yes: closing the window keeps the app |
| `PathResolver::resource_dir()` | `tauri/src/path/desktop.rs` | yes: `/usr/lib/Software Factory/backend` from the .deb |
| `tauri_plugin_single_instance::init(|app, args, cwd| ..)` | `tauri-plugin-single-instance/src/lib.rs` | compiled |
| `bundle.externalBin` (`<name>-<target triple>[.exe]`, installed next to the app without the triple), `bundle.resources` (map), `bundle.targets`, `bundle.windows.nsis.installMode: "currentUser"`, `bundle.linux.deb.depends` | `tauri-utils/src/config.rs` | yes on Linux: `/usr/bin/factory-backend` next to `/usr/bin/software-factory` |
| `std::os::unix::process::CommandExt::process_group(0)`; `std::os::windows::process::CommandExt::creation_flags` with `CREATE_NEW_PROCESS_GROUP` (0x200) and `CREATE_NO_WINDOW` (0x08000000) | Rust standard library; the flag values are Win32 constants | yes on Linux: the backend outlives the app; Windows compiled for `x86_64-pc-windows-gnu` |

| App commands from a page: `Builder::invoke_handler(generate_handler![..])`, `#[tauri::command] async fn` taking `AppHandle` and `WebviewWindow` (its `label()`); `app.withGlobalTauri` exposes `window.__TAURI__.core.invoke` (first-run wizard, ADR-0054) | `tauri/src/app.rs`, `tauri-macros`, `tauri-utils/src/config.rs` (`with_global_tauri`) | yes: the wizard on Ubuntu 24.04 under Xvfb, demo to real mode |
| Without an app ACL manifest, app commands are checked only for remote origins, and a remote origin needs an explicit `remote` capability: "remote content can never reach custom commands unless an explicit `remote` capability has been configured for them" (test `remote_origin_blocked_for_custom_commands_without_app_manifest`). Local is `tauri://localhost` or `http://tauri.localhost`; the backend's `http://127.0.0.1:<port>` is remote | `tauri/src/webview/mod.rs` (`is_local_url`, the IPC handler's ACL check) | from the source and its test; the app defines no capabilities, so the backend's UI cannot call the wizard's commands |
| `WebviewWindowBuilder::initialization_script(script)` (main frame only, runs before the page's scripts on every top-level navigation, remote pages included) and `.on_navigation(|url| -> bool)` (`false` cancels the navigation) for "Switch to real mode" (ADR-0057). `AppHandle::run_on_main_thread` runs at once when called on the main thread (`tauri-runtime-wry` `send_user_message`), so the wizard opens from another thread instead | `tauri/src/webview/webview_window.rs`, `tauri-runtime-wry/src/lib.rs` | compiled; **UNVERIFIED** in a running WebKitGTK or WebView2 window |

**UNVERIFIED:** that a backend started with these flags outlives the app on Windows (CI builds
it but does not run the GUI), and the NSIS per-user install itself.

## PDF and Word text (REQ-037, ADR-0046)

Checked on 2026-12-10 against the XML documentation shipped in the NuGet packages `PdfPig` 0.1.16
and `DocumentFormat.OpenXml` 3.5.1 (with `DocumentFormat.OpenXml.Framework` 3.5.1), and tried in
`Connectors/DocumentTextTests` on files the packages' own writers build (`Support/TestDocuments`)
and, in Playwright, on a hand-written PDF.

| Call | Where | Tried |
| --- | --- | --- |
| `UglyToad.PdfPig.PdfDocument.Open(byte[], ParsingOptions?)`, `GetPages()` | `UglyToad.PdfPig.xml` | yes: page order kept |
| `ContentOrderTextExtractor.GetText(Page, bool addDoubleNewline)` (namespace `UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor`) | `UglyToad.PdfPig.DocumentLayoutAnalysis.xml` | yes |
| `PdfDocumentEncryptedException` (thrown by `Open` for a PDF that needs a password) | `UglyToad.PdfPig.xml` | not tried: the builder writes no encrypted PDF |
| `PdfDocumentBuilder.AddStandard14Font`, `AddPage(PageSize)`, `PdfPageBuilder.AddText`, `Build()` (tests only) | `UglyToad.PdfPig.xml` | yes |
| `WordprocessingDocument.Open(Stream, bool isEditable, OpenSettings)`, `OpenSettings.MaxCharactersInPart`; `MainDocumentPart.Document.Body` | `DocumentFormat.OpenXml.xml`, `DocumentFormat.OpenXml.Framework.xml` | yes |
| `Paragraph.Descendants<Text>()`: `w:t` only, so `DeletedText` (`w:delText`) of a tracked deletion is not read; table paragraphs are body descendants | `DocumentFormat.OpenXml.xml` | yes: the deletion is left out, the table cell is read |
| `OpenXmlPackageException`, `InvalidDataException` for a file that is not a Word package | — (caught as any exception) | yes: a damaged `.docx` and a zip without a Word document are refused |

## Claude CLI and Copilot CLI detection (ADR-0058, ADR-0059)

Checked by hand with Claude Code 2.1.345 (`claude --help`, `claude auth status`), 2026-12-11:

| Used | What it does |
| --- | --- |
| `claude auth status` | Prints JSON with `loggedIn` (`true`/`false`), `authMethod`, `apiProvider`; the wizard reads `loggedIn` only. |
| `claude --version` | `2.1.345 (Claude Code)`. |
| `claude -p --input-format stream-json --output-format stream-json --verbose` | Headless streaming; `--verbose` is needed for stream-json output. |
| `--tools`, `--setting-sources`, `--strict-mcp-config`, `--disable-slash-commands`, `--no-session-persistence`, `--model`, `--effort` | In `claude --help`. |
| `--permission-mode manual`, `--permission-prompts host` | In `claude --help`: `manual` is a permission mode, `host` lets the SDK host or `--permission-prompt-tool` answer prompts. |
| `--permission-prompt-tool stdio`, `control_request`/`control_response` with `can_use_tool` | UNVERIFIED: the flag is not in `claude --help` of this version; the protocol follows the Claude Code SDK's and is covered only by recorded lines. |
| `copilot --version` | UNVERIFIED output format; the first line is shown. The Copilot CLI has no documented sign-in check. |
