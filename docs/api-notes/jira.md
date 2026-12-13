# Jira Data Center — REST API 2 (`JiraClient`)

Auth: personal access token as `Authorization: Bearer <token>`, Jira 8.14 and
later ("you have to pass it as a bearer token in the Authorization header").

| Port method | Call | Verified | Documentation |
| --- | --- | --- | --- |
| `ListIssuesAsync` | `GET /rest/api/2/search?jql=…&startAt=…&maxResults=…&fields=…` → `{startAt, maxResults, total, issues[{id, key, fields}]}`; 400 on bad JQL. Paged until `startAt >= total`. | spec `search_1` | [9.12 #api/2/search-search](https://docs.atlassian.com/software/jira/docs/api/REST/9.12.0/#api/2/search-search) |
| `GetIssueAsync` | `GET /rest/api/2/issue/{key}?fields=…` → `{id, key, fields}`; 404 → `null` | spec `getIssue` | [9.12 #api/2/issue-getIssue](https://docs.atlassian.com/software/jira/docs/api/REST/9.12.0/#api/2/issue-getIssue) |
| `GetIssueAsync` (comments) | `GET /rest/api/2/issue/{key}/comment?startAt=…&maxResults=…` → `{startAt, maxResults, total, comments[CommentJsonBean]}` | spec `CommentsWithPaginationJsonBean` | [9.12 #api/2/issue-getComments](https://docs.atlassian.com/software/jira/docs/api/REST/9.12.0/#api/2/issue-getComments) |
| `AddCommentAsync` | `POST /rest/api/2/issue/{key}/comment` body `{"body": …}` → 201 `CommentJsonBean{id, author{name, displayName}, body, created}` | spec `addComment` | [9.12 #api/2/issue-addComment](https://docs.atlassian.com/software/jira/docs/api/REST/9.12.0/#api/2/issue-addComment) |
| `CreateSubTaskAsync` | `POST /rest/api/2/issue` body `{fields:{project:{key}, parent:{key}, summary, description, issuetype:{name}}}` → 201 `{id, key, self}`; then `GetIssueAsync(key)` | spec `createIssue` ("the issueType field must correspond to a sub-task issue type … you must provide a parent field … containing the id or key of the parent issue") | [9.12 #api/2/issue-createIssue](https://docs.atlassian.com/software/jira/docs/api/REST/9.12.0/#api/2/issue-createIssue) |
| `CreateIssueAsync` (REQ-037, REQ-jby9) | `POST /rest/api/2/issue` body `{fields:{project:{key}, summary, description, issuetype:{name}, …FeatureFields, [AcceptanceCriteriaField], [EpicNameField or EpicLinkField]}}` → 201 `{id, key, self}`; then `GetIssueAsync(key)`. The epic of a new feature: `GET /rest/api/2/issue/{key}?fields=issuetype` for each Jira key of its context | spec `createIssue` (IssueUpdateBean `fields`: field id → value), the same call without `parent` | [9.12 #api/2/issue-createIssue](https://docs.atlassian.com/software/jira/docs/api/REST/9.12.0/#api/2/issue-createIssue) |
| `TransitionAsync` (REQ-jby9 AC6) | `GET /rest/api/2/issue/{key}?fields=…` (current status); `GET /rest/api/2/issue/{key}/transitions` → `{transitions:[{id, name, to:{name, statusCategory}}]}`; `POST /rest/api/2/issue/{key}/transitions` body `{transition:{id}}` → 204; 400 when the transition is not valid | spec `getTransitions`, `doTransition` (TransitionsMetaBean, IssueUpdateBean) | [9.12 #api/2/issue-getTransitions](https://docs.atlassian.com/software/jira/docs/api/REST/9.12.0/#api/2/issue-getTransitions), [#api/2/issue-doTransition](https://docs.atlassian.com/software/jira/docs/api/REST/9.12.0/#api/2/issue-doTransition) |
| `CheckProjectAsync` (REQ-jby9 AC7) | `GET /rest/api/2/myself`; `GET /rest/api/2/issue/createmeta/{project}/issuetypes?startAt=…&maxResults=…` → page `{start, size, last, total, values:[{id, name, subtask}]}`; for each type the factory creates `GET …/issuetypes/{id}?startAt=…&maxResults=…` → page of `{fieldId, name, required, hasDefaultValue}`; 400 when the project does not exist or the user cannot create in it. With `Jql`: `GET /rest/api/2/search?jql=…&maxResults=0&fields=summary`, 400 on bad JQL | spec `getCreateIssueMetaProjectIssueTypes`, `getCreateIssueMetaFields` (Jira 8.4+; CreateMetaIssueTypeBean, FieldMetaBean) | [9.12 #api/2/issue-getCreateIssueMetaProjectIssueTypes](https://docs.atlassian.com/software/jira/docs/api/REST/9.12.0/#api/2/issue-getCreateIssueMetaProjectIssueTypes), [#api/2/issue-getCreateIssueMetaFields](https://docs.atlassian.com/software/jira/docs/api/REST/9.12.0/#api/2/issue-getCreateIssueMetaFields) |

The issue's page in Jira's web UI (`JiraClient.BrowseUrl`, REQ-002 AC28) is `<base URL>/browse/<key>`,
the issue link Jira itself shows; it is a web page, not a REST call, so no request is made for it.
**UNVERIFIED** against the 9.12 REST documentation, which describes only the REST resources (`self`).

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
  so are the types of a new feature's issue (`Factory:Jira:FeatureIssueTypes`, else `FeatureIssueType`,
  default `Story`). The project key is checked against `^[A-Z][A-Z0-9_]*$` before the create call.
- **Sub-tasks are recognised by `issuetype.subtask`** (IssueTypeJsonBean), not by name (REQ-jby9 AC1);
  only when the flag is missing is the name compared with `SubTaskIssueType`.
- The search is `project = "KEY" ORDER BY key ASC`, or `project = "KEY" AND (<Factory:Jira:Jql>) ORDER BY key ASC`;
  the key must match `^[A-Z][A-Z0-9_]*$`, so nothing can be injected into the JQL from outside. The
  condition comes from the administrator's configuration and may not carry its own `ORDER BY`.
- **Extra fields** (`FeatureFields`, `SubTaskFields`) are sent as configured: field id → raw JSON
  value, as `createIssue`'s `fields` takes them (e.g. `components: [{name}]`, a select `{value}`, a
  number). The factory does not convert them (ADR-gcr8).
- **UNVERIFIED:** the Epic Name and Epic Link fields are Jira Software custom fields, not in the platform
  REST reference; the client writes the summary to Epic Name and the epic's key (a string) to Epic Link,
  as Jira Software DC takes them in practice. The project check shows whether the configured ids are on
  the create screen.
- **UNVERIFIED:** the 9.12 reference gives the createmeta page as `{start, size, last, total, values}`; some
  versions are reported to send `isLast`. The client stops at either, at `total`, or at an empty page.
- **UNVERIFIED:** createmeta can list `reporter` as required without a default, though Jira sets the
  signed-in user when a create leaves it out; the project check does not report it.
- A transition is chosen by its target status name (`to.name`, ignoring case), not by its id or name:
  ids differ between workflows, names are often generic (ADR-gcr8). Transition screens with required
  fields are not filled; such a move fails with Jira's 400 and is audited as failed.

## Sandbox seeding (`tools/jira-sandbox/seed.mjs`, ADR-jch7)

Verified in the 11.2.1 spec: `POST /rest/api/2/issuetype` (`name`, `description`, `type`; adds the type to
the default scheme), `POST /rest/api/2/field` (createCustomField: `name`, `description`, `type`,
`searcherKey`; 201), `POST /rest/api/2/screens/addToDefault/{fieldId}` (204), `POST /rest/api/2/project`
(`key`, `name`, `projectTypeKey`, `projectTemplateKey`, `lead`; 201). No REST resource creates a workflow or a field
configuration, so the script leaves those to the admin UI.

Run against Jira 9.12.42 (SDK sandbox, 2026-12-12):

- `addToDefault` answers **200** with the body `"CREATED"`, not 204 (11.2.1 spec) or 201 (9.12 reference).
- The custom field type `…customfieldtypes:textarea` with searcher `…:textsearcher` is accepted (201), and
  `POST /rest/pat/latest/tokens` (`name`, `expirationDuration` in days) returns `rawToken`, which works as a
  bearer token. Both were UNVERIFIED before.
- A project from a template gets its own issue type scheme and screens. `GET /rest/api/2/issuetypescheme`
  lists schemes without their issue types, even with `expand=issueTypes`; `GET /rest/api/2/issuetypescheme/{id}?expand=issueTypes`
  has them, `GET …/{id}/associations` lists the projects, and `PUT …/{id}` (`name`, `defaultIssueTypeId`,
  `issueTypeIds`; 200) **replaces** the list of types. `GET /rest/api/2/screens`, `GET /rest/api/2/screens/{id}/tabs`,
  `GET …/tabs/{tabId}/fields` and `POST …/tabs/{tabId}/fields` (`{"fieldId"}`; 200) put a field on a screen
  ([9.12 reference](https://docs.atlassian.com/software/jira/docs/api/REST/9.12.0/#api/2/screens-addField)).
  No resource says which screens a project uses; the templates name them `<KEY>: …`.
- Right after `POST /rest/api/2/field`, `GET /rest/api/2/field` can still leave the new field out, so a rerun
  just after a failed run may create a second field of the same name.
- `JiraClient` itself, through every `IIssueTracker` call and `CheckProjectAsync`, behaved as this table says.

## Recorded responses (`tools/jira-sandbox/record.mjs`, Jira 9.12.42)

The test files in `tests/Factory.Tests/Connectors/Recorded/jira` are real answers. What they showed
against the earlier files written from the documentation:

- `GET …/createmeta/{project}/issuetypes` for an unknown project: **400 with an empty body**
  (`Content-Type: application/json`, `Content-Length: 0`), not an `errorMessages` object.
- createmeta pages carry `isLast`, not `last`; the client reads either.
- A required field (field configuration) holds for every issue type the configuration covers, sub-tasks
  included, and createmeta lists a field only when it is on the type's create screen.
- JQL field names ignore case: `statuscategory != Done` is valid. An unknown field gives 400
  `Field '…' does not exist or you do not have permission to view it.`
- For a user with German as language, the system sub-task type reads **`Sub-Task`** and the status
  "To Do" **`Zu erledigen`**; types an admin created keep their name.
- A sub-task created with `"description": ""` reads back with `"description": null`.
- A sub-task whose type is not in the project's issue type scheme: 400
  `{"errors":{"issuetype":"The issue type selected is invalid."}}`; a type name that does not exist at all
  gives `issue type is required`, and a non-sub-task type with a parent `Issue type … is not a sub-task but a parent is specified.`
- Timestamps carry the server's offset (`+0000` in the sandbox).

## Jira PAT expiry

Not read from Jira: `/rest/pat/latest/tokens` lists the user's tokens but does not say which one a
request carries. The expiry date is recorded when the token is stored (ADR-0078,
`api-notes/connectivity-checks.md`).

## Sources

| System | Document (version) | Link |
| --- | --- | --- |
| Jira DC | OpenAPI spec, Jira Software Data Center 11.2.1 (includes the platform `/rest/api/2` resources) | https://developer.atlassian.com/server/jira/platform/jira_software_dc_11002_swagger.v3.json |
| Jira DC | REST reference 9.12.0 (examples of issue JSON) | https://docs.atlassian.com/software/jira/docs/api/REST/9.12.0/ |
| Jira DC | Personal access tokens | https://confluence.atlassian.com/enterprise/using-personal-access-tokens-1026032365.html |
