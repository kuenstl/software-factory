# GitHub — REST API (`GitHubClient`, REQ-032)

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

## GitHub issues as refinement context (`GitHubIssuesClient`, REQ-037)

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

## GitHub Issues as the issue tracker (`GitHubIssueTracker`, REQ-039, ADR-0055)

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
| `WebUrl` (REQ-002 AC28) | no call: `<GitUrl>/{o}/{r}/issues/{n}`, the form of an issue's `html_url` in the REST examples (`https://github.com/octocat/Hello-World/issues/1347`) | Built, not read, so a link needs no request. **UNVERIFIED** for an Enterprise Server with a path prefix. |

Gaps:
- **UNVERIFIED:** `parent_issue_url` is documented only as `string<uri>`; the parent's number is read
  from its last path segment (`…/repos/{o}/{r}/issues/{n}`), and a URL of another repository gives no parent.
- **UNVERIFIED:** the issue `type` field needs issue types to be set up for the organization;
  without it the type falls back to `Bug` for a `bug` label, else empty.
- The fine-grained permission is `Issues` (read and write), as for REQ-037 above.
- Acceptance criteria (REQ-039 AC4) are read from the `body` Markdown, not from an API field: the list items under the configured heading.

## The GitHub CLI's token (`GhCliSecretProvider`, REQ-039, ADR-0056)

`gh auth token [--hostname HOST] [--user USER]` "outputs the authentication token for an account on a
given GitHub host" (`gh auth token --help`, GitHub CLI; checked on the installed CLI on 2026-12-11).
The factory runs it without a shell, with `GH_PROMPT_DISABLED=1` and a 10 s limit, and takes a
non-zero exit or an answer with white space as "no sign-in".
- **UNVERIFIED:** that the OAuth token `gh auth login` stores is accepted for REST calls and as the
  password of git over HTTPS as a personal access token is (not tried against a live GitHub).

## Sources

| System | Document (version) | Link |
| --- | --- | --- |
| GitHub | REST API (version 2026-03-10): branches, pulls, pull review comments, issue comments, authentication, getting started (User-Agent, media types), pagination | https://docs.github.com/en/rest/branches/branches, …/rest/pulls/pulls, …/rest/pulls/comments, …/rest/issues/comments, …/rest/authentication/authenticating-to-the-rest-api, …/rest/using-the-rest-api/getting-started-with-the-rest-api, …/rest/using-the-rest-api/using-pagination-in-the-rest-api |
| GitHub | Enterprise Server REST quickstart (`http(s)://HOSTNAME/api/v3`) | https://docs.github.com/en/enterprise-server@latest/rest/quickstart |
| GitHub | Tokens over git HTTPS: personal access tokens, GitHub App installation tokens | https://docs.github.com/en/authentication/keeping-your-account-and-data-secure/managing-your-personal-access-tokens#using-a-personal-access-token-on-the-command-line, https://docs.github.com/en/apps/creating-github-apps/authenticating-with-a-github-app/authenticating-as-a-github-app-installation |
