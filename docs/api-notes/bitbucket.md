# Bitbucket Data Center — REST API 1.0 (`/rest/api/latest`, `BitbucketClient`)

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
| `GetPullRequestDiffAsync` | `GET …/pull-requests/{id}.diff` → `text/plain` raw diff; 404 if missing | `streamRawDiff_2` | the files are named `src://path` / `dst://path`, rewritten to `a/` / `b/` (see below) |
| `AddPullRequestCommentAsync` | `POST …/pull-requests/{id}/comments` body `{text}` or `{text, anchor:{path, line, lineType: ADDED\|CONTEXT, fileType: TO}}` → 201 `{id, text, author, createdDate}` | `createComment_2` | "if no diffType is provided and no fromHash/toHash pair is provided the diffType will be resolved to 'EFFECTIVE'"; `path` is a string in the documented example; `lineType` enum `ADDED`, `REMOVED`, `CONTEXT` ("a line that was unmodified but is in the vicinity of the diff", `RestCommentThreadDiffAnchor`). A line the diff does not show is not anchored: the review posts a general comment naming it (REQ-007 AC12) |

Rate limiting: "When a user is rate limited, they'll know immediately as they'll receive an
HTTP 429 error message (too many requests)." It is a token bucket per user (the documented
example refills 5 tokens per second), so a short wait is enough. `RateLimitRetryHandler` sends
the request again up to 3 times, after `Retry-After` (capped at 30 s) or 1, 2, 4 s. A 429 comes
from the limiter before the request is handled, so a write sent again is done once.

Seen on a real Bitbucket 10.5.4 (the local sandbox, `docs/bitbucket-sandbox.md`, 2026-12-13); the
recorded responses in `tests/Factory.Tests/Connectors/Recorded/bitbucket` come from it:
- The raw diff names files `diff --git src://path dst://path`, `--- src://path`, `+++ dst://path`,
  not git's `a/` and `b/`. The spec's only options are `contextLines` and `whitespace`, so
  `BitbucketClient` rewrites the header lines before a file's first hunk (REQ-015 AC9). Without
  `contextLines` the diff carries more context than git's 3 lines (a change at line 9 gave one hunk
  from line 1).
- A missing pull request's `.diff` answers 404 with the JSON error body, even with `Accept: text/plain`.
- `createdDate` is epoch milliseconds (it matched the clock of the recording).
- A description of 32768 characters is accepted; 32769 is refused with 400
  `{"errors":[{"context":"description","message":"Please enter a value between 1 and 32768 characters"}]}`.
- The 409 for a second open pull request of the same branches carries the open one as `existingPullRequest`.
- A `CONTEXT` anchor on a line the diff shows unchanged is accepted (201); the answer's `anchor` adds
  `fromHash`, `toHash`, `diffType: EFFECTIVE` and `orphaned`.
- A personal HTTP access token works as `Authorization: Bearer` for REST, and a repository access
  token for git over HTTP (`seed.mjs`).

Gaps:
- The returned comment's `anchor` is not parsed; the client returns the anchor it sent.
- **UNVERIFIED:** whether the 429 carries `Retry-After`; the rate-limiting page does not say. Without it the handler backs off 1, 2, 4 s.
- The length limit of a pull request description: the spec gives no `maxLength`; Atlassian's
  feature request BSERV-14135 names 32768 characters, and the sandbox confirms it (above). The client
  cuts a longer description to `Factory:Bitbucket:MaxDescriptionLength` (32000) with a note.

## Pushing a branch (git over HTTPS, `GitCliPusher`)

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
- A review fix adds one commit to an existing branch (`PushCommitAsync`, REQ-nj7d, ADR-wkm7):
  `git fetch --depth=1 <url> refs/heads/<branch>`, `git rev-parse FETCH_HEAD` must equal the head
  the fix started from, then `git checkout FETCH_HEAD`, `git apply --index`, `git commit`, and a
  plain `git push --porcelain --no-verify <url> HEAD:refs/heads/<branch>` without any force or lease:
  git's documented default refuses a non-fast-forward update ("rejected … (non-fast-forward)" /
  "fetch first"), so a branch that moved between the fetch and the push is never overwritten.
  Tried locally with git 2.43 against a bare repository (`GitCliPusherTests`).
- The project key is lower-cased in the clone URL, as in the documentation's example.

## Keeping the source mirror (git over HTTPS, `GitSourceMirror`, REQ-021)

Same clone URL and token header as pushing. Every git call of `GitRunner` (pusher and
mirror) adds `-c core.hooksPath=/dev/null -c core.fsmonitor=false --no-replace-objects` (ADR-0017).

- Steps per refresh: `git init` (once), `git fetch --prune --no-tags <url> +refs/heads/<base>:refs/heads/<base>`,
  `git rev-parse --verify refs/heads/<base>^{commit}`, `git checkout --force --detach <commit>`, `git clean -d --force -x`.
  The working tree stays detached, so git allows the fetch to update `refs/heads/<base>`.
- Tried locally with git 2.43 against a bare repository (`GitSourceMirrorTests`).

## Sources

| System | Document (version) | Link |
| --- | --- | --- |
| Bitbucket DC | OpenAPI spec, Bitbucket Data Center 10.5 | https://developer.atlassian.com/server/bitbucket/10.5.swagger.v3.json |
| Bitbucket DC | REST intro 10.5 | https://developer.atlassian.com/server/bitbucket/rest/v1005/intro/ |
| Bitbucket DC | HTTP access tokens (REST and git over HTTPS) | https://confluence.atlassian.com/bitbucketserver/http-access-tokens-939515499.html |
| Bitbucket DC | Improving instance stability with rate limiting (11.0) | https://confluence.atlassian.com/bitbucketserver/improving-instance-stability-with-rate-limiting-976171954.html |
| Bitbucket DC | Local sandbox (Atlassian Plugin SDK 8.2.8, Bitbucket 10.5.4), ADR-92wy | docs/bitbucket-sandbox.md |
| Bitbucket DC | BSERV-14135 "Ability to increase pull request description field character limit" | https://jira.atlassian.com/browse/BSERV-14135 |
