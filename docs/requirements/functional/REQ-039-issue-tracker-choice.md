## REQ-039: Choosing the issue tracker

- **Status:** Implemented
- **Milestone:** 10
- **Rationale:** A team whose code lives on GitHub often keeps its tickets in GitHub Issues, not in Jira. Choosing the tracker should be configuration, like source control (REQ-032) and the build server (REQ-033), and the first-run wizard (REQ-017 AC5) should offer it (ADR-0054).

### User story

As a team on GitHub, I want to say that our tickets are the issues of a GitHub repository, so that the factory refines, plans and comments on them without a Jira.

### Acceptance criteria

1. `Factory:IssueTracker` names the system behind `IIssueTracker`: `Jira` (the default, REQ-015) or `GitHubIssues`. Only the named system is configured, validated and wired; the other needs no settings.
2. With `GitHubIssues`, `GitHubIssueTracker` reads the issues of the repository `Factory:IssueRepository:Owner`/`Name` (empty: the code repository `Factory:Repository`) over the GitHub REST API of `Factory:GitHub` (REQ-032 AC2, AC3), with the GitHub token. The tracker's project is `owner/name`; it answers for no other project.
3. A ticket's key is `<PREFIX>-<number>`: the prefix is `Factory:GitHub:IssueKeyPrefix`, or else the repository name in capitals without other characters (`webshop` → `WEBSHOP-42`). Keys of another prefix are not this tracker's.
4. Pull requests in the issues list are not tickets. A sub-issue is a sub-task of its parent and so not a ticket; the factory's sub-tasks are created as sub-issues. An issue's type is its GitHub issue type, else `Bug` for a `bug` label; its status is `open` or `closed`. GitHub Issues has no acceptance-criteria field: the list is empty.
5. Comments and new issues go through the same audited write path as Jira's (Rule 6). "Not found" is mapped as in REQ-015.
6. The first-run wizard offers Jira or GitHub Issues, then the address and project of the one chosen; the first-run check (REQ-031 AC6) and the token list follow the choice (`github-token` for issues, repository and Actions alike).
7. Demo mode is unchanged: it always uses the in-memory fake.

### Out of scope

- Jira Cloud, GitLab issues, Azure Boards.
- GitHub Projects fields (status columns, custom fields) beyond the issue's open or closed state.

### Open questions

- Unverified against a live GitHub (marked in `docs/api-notes.md`): the shape of `parent_issue_url` (`…/repos/{owner}/{repo}/issues/{number}`), from which the parent's key is read.
