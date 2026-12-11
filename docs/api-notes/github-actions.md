# GitHub Actions — REST API (`GitHubActionsClient`, REQ-033)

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

## Sources

| System | Document (version) | Link |
| --- | --- | --- |
| GitHub | Actions REST API (version 2026-03-10): workflow dispatch, workflow runs, artifacts | https://docs.github.com/en/rest/actions/workflows#create-a-workflow-dispatch-event, …/rest/actions/workflow-runs, …/rest/actions/artifacts |
| GitHub | Workflow syntax (`workflow_dispatch` inputs, `permissions`), actions/upload-artifact README | https://docs.github.com/en/actions/writing-workflows/workflow-syntax-for-github-actions, https://github.com/actions/upload-artifact |
| .NET | `SocketsHttpHandler` redirect handling (`RedirectHandler.cs`) | https://github.com/dotnet/runtime/blob/main/src/libraries/System.Net.Http/src/System/Net/Http/SocketsHttpHandler/RedirectHandler.cs |
