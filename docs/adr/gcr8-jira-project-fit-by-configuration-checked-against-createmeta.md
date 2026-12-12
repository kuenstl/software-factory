# ADR-gcr8: Jira project fit by configuration, checked against createmeta

- **Status:** Accepted
- **Date:** 2026-12-12
- **Requirements:** REQ-jby9, REQ-015, REQ-037, QUAL-006

## Context

The Jira client created issues with project, summary, description and issue type only, synced the
whole project and compared the issue type's name with "Sub-task" to leave sub-tasks out. Customised
Jira DC projects break each of these: required custom fields reject the create with a 400 at the
moment someone approves a spec, Epics need an Epic Name, translated or custom sub-task types come
back as tickets, and the sync pulls every closed issue. The factory also never moved an issue in the
team's workflow.

## Decision

- **Configuration, not discovery.** Extra fields for created issues are configured per kind
  (`FeatureFields`, `SubTaskFields`) as field id → raw JSON value, exactly what Jira's REST API takes.
  The factory does not guess values from `allowedValues` or defaults: a wrong guess writes wrong
  data into the team's tracker. Raw JSON is unambiguous where .NET configuration binding is not
  (numbers, arrays and objects all arrive as strings or sections); it is parsed and checked at start.
- **Checked before anyone approves.** The health page's Jira check reads
  `GET /rest/api/2/issue/createmeta/{project}/issuetypes` and `…/issuetypes/{id}` (Jira 8.4 and later)
  and names every required field without a default that nothing fills, every configured field that
  is not on the create screen and every missing or wrong issue type. A problem shows on the health
  page instead of as a failed approval.
- **Sub-tasks by Jira's `issuetype.subtask` flag**, carried on `Issue.IsSubTask`, never by name.
- **The sync condition is a JQL fragment** ANDed with the project clause. It comes from the
  configuration, which only an administrator writes, so it is not untrusted input; it may not carry
  its own `ORDER BY`, which would break the key order paging relies on. The default stays the whole
  project, so existing installations do not lose tickets on upgrade.
- **Workflow moves by target status name.** `Workflow:SpecApproved`, `RunStarted` and
  `PullRequestOpened` name a status; the client picks the transition whose `to.name` matches from
  `GET /rest/api/2/issue/{key}/transitions` and posts its id. Status names are what teams see on
  their board; transition ids differ between workflows and transition names are often generic
  ("Start"). The port exposes `StatusFor(step)` so the orchestrator writes (and audits) nothing for
  an unconfigured step. A failed move is audited as failed and logged, never failing the approval or
  the run: the board is a mirror of the factory's work, not a precondition of it.
- **The epic comes from the context.** A new feature is linked (`EpicLinkField`) to the first Jira
  epic in its refinement context, which the developer already adds by naming it in the chat; no new
  UI. Creating an Epic fills `EpicNameField` with the feature's name.
- **The issue type of a new feature** is chosen in the draft from `FeatureIssueTypes` when there is
  more than one; it decides the run type through REQ-010 AC10.

## Alternatives

- **Fill required fields from `createmeta` defaults or the first allowed value.** Silent and wrong
  for fields like Team or Product; rejected.
- **A free-form JSON section bound into a `JsonNode`.** .NET configuration loses JSON types
  (everything becomes a string), so `5` story points and `"5"` could not be told apart.
- **Transitions by id or by transition name.** Ids differ per workflow and Jira instance; names
  such as "Start progress" vary between workflows of the same project. Target status names are
  stable and visible.
- **Discover Epic Name and Epic Link by their custom field type keys** (`gh-epic-label`,
  `gh-epic-link`). Saves two settings, but the keys are not in the REST documentation; the project
  check shows whether the configured ids are on the create screen instead.
- **A configurable default JQL of `statusCategory != Done`.** Would drop tickets from existing
  installations on upgrade; the setup guide (docs/desktop-and-server.md) shows it as an example instead.

## Consequences

- An administrator writes field ids and JSON once per project; the health page says what is missing.
- The ticket sync can be narrowed to the issues the team works on, which also makes the minute-by-minute
  sync of large projects cheaper.
- Every workflow move is one more audited outbound write per approval, run start and pull request.
- `IIssueTracker` grows by `FeatureIssueTypes`, `StatusFor` and `TransitionAsync`; GitHub Issues
  answers with no types and no statuses.
