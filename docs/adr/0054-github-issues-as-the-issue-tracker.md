# ADR-0054: GitHub Issues as the issue tracker, with Jira-shaped keys

- **Status:** Accepted
- **Date:** 2026-12-11
- **Requirements:** REQ-039, REQ-017 (AC5), REQ-031 (AC6)

## Context

The issue tracker was always Jira (REQ-015). Source control and the build server can already be
GitHub (ADR-0034, ADR-0035), so a team on GitHub still needed a Jira only for its tickets. The
first-run wizard (ADR-0053) should let it choose. The factory works with ticket keys
everywhere (`Ticket.Key`, runs, refinements, branch names, the UI); Jira keys look like
`ACME-42`, GitHub issues have a number per repository. Jira has sub-tasks; GitHub has sub-issues.

## Decision

- `Factory:IssueTracker` (`Jira` default, or `GitHubIssues`) picks the `IIssueTracker`, as
  `Factory:SourceControl` and `Factory:BuildServer` pick theirs. Only the chosen one is wired.
- `GitHubIssueTracker` (in `Factory.Connectors/GitHub`) reads the issues of
  `Factory:IssueRepository` (empty: the code repository) with the same GitHub settings and token
  as the other GitHub connectors.
- Keys keep Jira's shape: `<PREFIX>-<number>`, the prefix from `Factory:GitHub:IssueKeyPrefix`
  or the repository name in capitals. The rest of the factory keeps one key format.
- The tracker's project is `owner/name`. `FactoryOptions.TrackerProject` gives the project of
  whichever tracker is configured, so the ticket sync and refinement do not branch on the system.
- Pull requests are dropped from the issues list; sub-issues are the tracker's `Sub-task`
  type, so the existing rule "sub-tasks are not tickets" holds for both.

## Alternatives

- **Keys as `#42` or `owner/repo#42`.** Fits GitHub, but every place that parses or shows a
  key, and branch names, would need a second format.
- **Reuse `IGitHubIssues` (REQ-037's refinement context).** That port reads context for a
  refinement; making it the tracker would mix two roles with different repositories.
- **Labels for sub-tasks.** Sub-issues are GitHub's own parent link and are shown by GitHub.

## Consequences

- A team on GitHub needs one token, `github-token`, for issues, repository and Actions.
- GitHub Issues has no acceptance-criteria field: the ticket's list stays empty, and the
  refinement writes criteria as before.
- The UI's wording still says "Jira" in some places (e.g. the status column); it is the
  tracker's status either way.
- The wizard also got two review fixes recorded in REQ-017 AC5: it shows only on a first install,
  and it saves the mode only after the backend stopped. ADR-0053's decision is unchanged.
