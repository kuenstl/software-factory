# TeamCity — REST API (`/app/rest`, JSON, `TeamCityClient`)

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
- An unknown build configuration on `POST /app/rest/buildQueue` answers 404 (seen on 2026.2.3, below); 404 is mapped to `KeyNotFoundException`, anything else to `ConnectorException`.
- CSRF: the docs say CSRF tokens only affect integrations that enabled `rest.cors.origins`; the orchestrator does not use CORS.

Seen on a real TeamCity 2026.2.3 (the local sandbox, `docs/teamcity-sandbox.md`, 2026-12-13); the recorded
responses in `tests/Factory.Tests/Connectors/Recorded/teamcity` come from it, called with a user's access token:
- `GET /app/rest/builds/id:{id}` answers 200 for a build that is still queued (`state: queued`), so the
  fallback to `buildQueue/id:{id}` is only taken on a 404. After a cancel through the queue the build reads
  `state: finished`, `status: UNKNOWN`, `statusText: Canceled`.
- A password parameter's value does not come back in the queue's answer.
- `PUT /app/rest/users/username:{name}/password` with the new password as `text/plain` answers 204 (the recorder sets the
  service user's password so).
- Artifact listings carry `name`, `size`, `modificationTime`, `href` and `content` or `children`, but no
  `fullName`; the client builds the path from the folder and the name.
- A missing artifact answers 404 with an XML body; an unknown build, queue item or build configuration 404 with JSON.
- Nine `##teamcity[testFinished]` service messages give `statusText: Tests passed: 9`.
- Setup the REST reference does not show, as it worked: `POST /app/rest/users/username:{u}/tokens/{name}` as the
  user itself returns the token in `value`; `POST …/buildTypes/{id}/steps` with type `simpleRunner` and
  `script.content`; `PUT …/buildTypes/{id}/settings/artifactRules` as text/plain; the git VCS root property
  `teamcity:branchSpec`. A new server has per-project permissions off and refuses role assignments (400);
  git roots with `file://` URLs are refused ("Local file URLs are forbidden").

Approval comment (milestone 5): the body is sent as plain text with Markdown
headings and bullets. Jira DC renders comments with its wiki renderer, so `#`
and `##` show as numbered/plain lines, not headings. UNVERIFIED how it reads in
the customer's Jira; converting to wiki markup (`h1.`, `*`) is a small change in
`RefinementDraft.JiraComment` once seen.
The visible feature files (REQ-038) follow the spec, each in a `{code}` … `{code}`
block, the wiki renderer's preformatted block ([Jira text formatting notation](https://jira.atlassian.com/secure/WikiRendererHelpAction.jspa?section=all)); UNVERIFIED in the customer's Jira, like the headings.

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

## Sources

| System | Document (version) | Link |
| --- | --- | --- |
| TeamCity | Local sandbox (TeamCity 2026.2.3), ADR-92wy | docs/teamcity-sandbox.md |
| TeamCity | REST API reference 2026.2: start builds, build details, finished builds (artifacts), authentication, Build/Files/File entities | https://www.jetbrains.com/help/teamcity/rest/start-and-cancel-builds.html, …/get-build-details.html, …/manage-finished-builds.html, …/teamcity-rest-api-documentation.html, …/build.html, …/files.html, …/file.html |
