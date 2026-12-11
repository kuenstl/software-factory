# ADR-0054: GitHub Issues as the issue tracker, keyed after the board or repository, with the token from the GitHub CLI

- **Status:** Accepted
- **Date:** 2026-12-11
- **Requirements:** REQ-039, REQ-032, REQ-037, QUAL-001, QUAL-005, QUAL-006

## Context

The factory takes its tickets from Jira (REQ-015). Source control and the build server can already be
GitHub (ADR-0034, ADR-0035); ADR-0034 named `Factory:IssueTracker` as the switch for GitHub Issues.
`IIssueTracker` speaks of project keys, issue keys, sub-tasks, issue types and acceptance criteria; GitHub
has issue numbers per repository, sub-issues, optional organisation issue types and no criteria field.
Everything above the port (ticket sync, refinement, plans, bundles, branch names, feature file names)
expects a key `<PROJECT>-<number>`. Teams on GitHub usually sign in with the GitHub CLI and do not want to
create and rotate one more personal access token.

## Decision

- `Factory:IssueTracker` (`Jira`, the default, or `GitHub`) picks the client behind `IIssueTracker`. With
  `GitHub`, `GitHubIssueTracker` reads and writes the issues of `Factory:Repository` over the REST API with
  the `Factory:GitHub` settings; Jira is not configured. An `IssueProject` (system and project key) is
  registered for the services that name the project or the tracker.
- Issue `#42` is the ticket `<prefix>-42`, where the prefix is a configured board name
  (`Factory:GitHub:IssueKeyPrefix`) or the repository's name, lower case, `a-z0-9-` only. The key keeps the
  `<project>-<number>` shape every consumer already handles; the bundle's key check accepts lower case.
- Sub-tasks are sub-issues, created in one call with `parent_issue_id`. The issue type is the GitHub issue
  type or `Issue`; sub-issues report `Sub-task`, so the ticket sync leaves them out as before. Acceptance
  criteria are the list items under a configurable heading of the body. The spec comment uses Markdown fences.
- The audit actions of tracker writes become `issues.comment`, `issues.subtask` and `issues.create` for both
  systems (as ADR-0035 did for `scm.*`); stored `jira.*` entries are not rewritten.
- The GitHub token comes from `gh auth token --hostname <host>` by default (`Factory:GitHub:TokenSource=GhCli`),
  through `GhCliSecretProvider` wrapped around the configured secret store; when `gh` has no sign-in the
  stored `github-token` is used, so installations that stored one keep working. `TokenSource=Store` never runs
  `gh`; the server installer sets it. The token stays in the orchestrator like every other token.

## Alternatives

- **GitHub's own references as keys (`#42`, `owner/repo#42`).** Rejected: `#` and `/` are not safe in branch
  and file names, and every key check and sort would need a second shape.
- **Upper-case prefixes (`FLOW-42`), like Jira.** Rejected: the team asked for `flow-42`, and repository
  names are lower case on GitHub by convention; the key check is widened instead.
- **Labels as issue types and sub-tasks as task-list items in the body.** Rejected: sub-issues and issue types
  are GitHub's own features and keep the issue's body the person's text.
- **An OAuth device flow in the factory's UI.** Rejected for now: `gh auth login` already does it, and the
  factory would have to register an OAuth app per GitHub Enterprise Server.
- **Only `gh`, no stored token.** Rejected: a Windows service account has no `gh` sign-in (REQ-018).

## Consequences

- A GitHub team sets `Factory:IssueTracker=GitHub`, optionally a board name, signs in with `gh` and starts.
- The `gh` token usually has wide scopes (`repo`, `read:org`, `gist`), wider than a fine-grained token with
  `Contents`, `Pull requests` and `Issues`; teams that share a server store a fine-grained token (RISK-013).
- The demo agents answer `thermostat-<n>` as `ACME-<n>`, so the GitHub demo shows the same curated tickets.
- Some field names still say Jira (`SubTask.JiraKey`, `TicketDto.JiraStatus`, `ContextKind.JiraIssue`); they
  are kept to avoid a database migration and an API change, and mean "the tracker's".
