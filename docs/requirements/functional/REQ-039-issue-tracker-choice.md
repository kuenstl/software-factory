## REQ-039: GitHub Issues as the issue tracker

- **Status:** Implemented
- **Milestone:** 10
- **Rationale:** Not every team keeps its tickets in Jira. A team whose code and issues live on GitHub should refine, create and plan its work in the factory by changing configuration, not code, and without managing yet another token (ADR-0054).

### User story

As a team on GitHub, I want the factory to take its tickets from our repository's GitHub issues and to write the refinement back there, so that we refine, create and plan features where we already track them.

### Acceptance criteria

1. `Factory:IssueTracker` names the system behind `IIssueTracker`: `Jira` (the default, REQ-015) or `GitHub`. Only the named system is configured, validated and wired; with `GitHub` no `Factory:Jira` settings are needed. The tickets are the issues of `Factory:Repository:Owner`/`Name`, read and written over the GitHub REST API from `Factory:GitHub` (REQ-032 AC2, AC3).
2. Issue `#42` is the ticket `<prefix>-42`. The prefix is `Factory:GitHub:IssueKeyPrefix` (a board or team name, e.g. `flow` gives `flow-42`) or else the repository's name, in lower case with every run of other characters than `a-z` and `0-9` made one `-` (`Flow.App` gives `flow-app-42`). A prefix that does not start with a letter stops the start. Branches (`factory/flow-42-<run>`), feature files and bundles take the key as they take a Jira key.
3. The ticket sync lists the repository's issues of `Factory:GitHub:IssueState` (`open` by default, `closed` or `all`), page by page, in number order. Pull requests are not tickets. An issue's type is its GitHub issue type (e.g. `Feature`, `Bug`) or `Issue` when it has none; the run type is picked from it as from a Jira issue type (REQ-010 AC10). Sub-issues are sub-tasks and are not synced as tickets. The status is the issue's state.
4. The acceptance criteria of an issue are the list items (`-`, `*`, `+`, `1.`, `1)`, task list boxes included) under the heading named `Factory:GitHub:AcceptanceCriteriaHeading` (default "Acceptance criteria") in its body, up to the next heading.
5. Approving a refinement creates one sub-issue per sub-task under the ticket's issue and one comment with the spec; the visible feature files are Markdown `gherkin` code blocks. Approving a new feature first creates an issue in the repository, of the type `Factory:GitHub:FeatureIssueType` when set (REQ-037 AC8). Every write goes through the one outbound write path and is audited as `issues.comment`, `issues.subtask` and `issues.create`, for Jira too (QUAL-006); entries written before keep their `jira.*` names.
6. While the tickets are GitHub issues, a Jira issue cannot be added as refinement context (the refusal says why), GitHub issues can (REQ-037 AC1), and the ticket being refined cannot be added as its own context. Of the issues named in the chat (REQ-037 AC12) only GitHub issues join the context; Jira keys are passed over. The UI and the messages name the configured tracker instead of Jira.
7. Demo mode keeps the in-memory Jira by default. With `Factory:IssueTracker=GitHub` it uses the demo tickets as in-memory GitHub issues `thermostat-101` … `thermostat-108`, refined, planned and run as their `ACME` twins.
8. The orchestrator's GitHub token comes from the GitHub CLI's sign-in by default (`Factory:GitHub:TokenSource=GhCli`): it runs `gh auth token --hostname <host of Factory:GitHub:GitUrl>` (with `--user` from `Factory:GitHub:GhUser`, `gh` from `Factory:GitHub:GhPath`), keeps the answer in memory for five minutes and never logs it. When `gh` is missing or not signed in, the stored `github-token` is used; when neither exists, the error says to run `gh auth login` or store the token. `TokenSource=Store` uses only the stored token. The health page says where the token came from, never the token. The token stays in the orchestrator and is guarded by the leak check (QUAL-001, QUAL-005); it serves source control and GitHub Actions too.

### Business rules

- "Not found" is mapped as in REQ-015: an issue or key that is not this repository's reads as missing, a write to it throws.
- Every REST call is recorded in `docs/api-notes.md`; what was not tried against a live GitHub is marked UNVERIFIED there.

### Out of scope

- GitHub Projects boards (fields, columns, iterations) as the source of tickets; the board name is only the key prefix.
- Issues of more than one repository, and labels as issue types.
- Signing in to GitHub from the factory's UI (OAuth device flow); `gh auth login` does that.

### Open questions

- Unverified against a live GitHub: that `parent_issue_id` takes the parent's `id` (not its number) and that "Get an issue" returns `type` and `parent_issue_url` as "List repository issues" does; that a `gh` OAuth token works for REST and git over HTTPS as a personal access token does.
