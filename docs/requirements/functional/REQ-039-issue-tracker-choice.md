## REQ-039: Choosing the issue tracker

- **Status:** Implemented
- **Milestone:** 10
- **Rationale:** A team whose code lives on GitHub often keeps its tickets in GitHub Issues, not in Jira. Choosing the tracker should be configuration, like source control (REQ-032) and the build server (REQ-033), and the first-run wizard (REQ-017 AC5) should offer it (ADR-0055).
- **Gherkin:** `Acceptance/Features/IssueTrackerChoice.feature`
- **Tests:** `Connectors/GitHubIssueTrackerTests`, `Web/RealModeReadinessTests` (GitHub Issues), `Web/SetupCommandTests` (`issueTracker`), `Connectors/GhCliSecretProviderTests`, `Web/ConnectorWiringTests` (gh token), `Refinements/RefinementDraftTests` (Markdown), `Web/RealModeTests` (stale tickets); Vitest `ui/src/lib/onboarding.test.ts` (GitHub Issues sync), `ui/src/lib/tracker.test.ts`, `ui/src/lib/markdown.test.ts` (GitHub issue bodies)
- **Implementation:** `Factory.Connectors/GitHub/GitHubIssueTracker.cs`, `Factory.Core/FactoryMode.cs` (`IssueTrackerSystem`, `TrackerProject`), `Factory.Web/Hosting/FactoryServiceCollectionExtensions.cs` (`AddFactoryConnectors`), `Factory.Web/Hosting/TicketSync.cs`, `Factory.Web/Hosting/RealModeReadiness.cs`, `Factory.Web/Hosting/SetupCommand.cs`, `desktop/dist/setup.html`, `Factory.Connectors/GitHub/GhCliSecretProvider.cs`, `Factory.Core/Refinement/RefinementDraft.cs` (`JiraComment`), `ui/src/lib/onboarding.ts`, `ui/src/lib/tracker.ts`, `ui/src/lib/components/TicketText.svelte`, `ui/src/lib/markdown.ts`, `ui/src/lib/components/markdown/`

### User story

As a team on GitHub, I want to say that our tickets are the issues of a GitHub repository, so that the factory refines, plans and comments on them without a Jira.

### Acceptance criteria

1. `Factory:IssueTracker` names the system behind `IIssueTracker`: `Jira` (the default, REQ-015) or `GitHubIssues`. Only the named system is configured, validated and wired; the other needs no settings.
2. With `GitHubIssues`, `GitHubIssueTracker` reads the issues of the repository `Factory:IssueRepository:Owner`/`Name` (empty: the code repository `Factory:Repository`) over the GitHub REST API of `Factory:GitHub` (REQ-032 AC2, AC3), with the GitHub token. The tracker's project is `owner/name`; it answers for no other project.
3. A ticket's key is `<PREFIX>-<number>`: the prefix is `Factory:GitHub:IssueKeyPrefix`, or else the repository name in capitals without other characters (`webshop` → `WEBSHOP-42`). Keys of another prefix are not this tracker's.
4. Pull requests in the issues list are not tickets. A sub-issue is a sub-task of its parent and so not a ticket; the factory's sub-tasks are created as sub-issues. An issue's type is its GitHub issue type, else `Bug` for a `bug` label; its status is `open` or `closed`. GitHub Issues has no acceptance-criteria field: the list items under the heading `Factory:GitHub:AcceptanceCriteriaHeading` in the body (default `Acceptance criteria`, any level, case ignored, task-list boxes dropped) stand in; without the heading the list is empty.
5. Comments and new issues go through the same audited write path as Jira's (Rule 6). "Not found" is mapped as in REQ-015.
6. The first-run wizard offers Jira or GitHub Issues, then the address and project of the one chosen; the first-run check (REQ-031 AC6) and the token list follow the choice (`github-token` for issues, repository and Actions alike).
7. Demo mode is unchanged: it always uses the in-memory fake.
8. The GitHub token (issues, repository and Actions alike) comes from the GitHub CLI's sign-in by default (`Factory:GitHub:TokenSource=GhCli`): the orchestrator runs `gh auth token --hostname <host>` (`--user` from `Factory:GitHub:GhUser`), keeps the answer in memory for a few minutes and never logs it. Without a sign-in it uses the stored `github-token`; with neither, the secret is missing and the message says to run `gh auth login`. `TokenSource=Store` never runs `gh` (server hosting sets it). The token stays in the orchestrator (QUAL-001). The health page says where the token came from, never the token; the first-run check lists `github-token` as optional with `GhCli` (ADR-0056).
9. The spec comment written on approval to a GitHub issue shows the visible feature files as Markdown `gherkin` code blocks, not Jira's `{code}` blocks.
10. The UI names the configured tracker where it said Jira (the refinement, plan, home and health pages): "GitHub" and "sub-issue" with GitHub Issues.
11. With GitHub Issues, the refinement page renders the issue body as Markdown, the way GitHub shows it: headings, paragraphs with their line breaks, bulleted, numbered and task lists, tables, fenced code, quotes, rules, `code` spans, **bold**, *emphasis*, ~~strike~~, and links as their text. No Markdown marker (`|`, `**`, `##`, backticks) stays visible. The UI builds the elements from a parsed tree and never inserts the text as HTML, so HTML in an issue body shows as text (QUAL-004). A Jira description stays plain text.
12. The ticket sync keeps only the tickets the tracker lists: after a sync that succeeds, a ticket whose key the configured project did not list (a demo ticket left in the database before ADR-0064, another tracker's ticket, a deleted issue) is no longer a ticket, so nothing is refined or written for it (ADR-0072). Its refinements, plans, runs and audit entries stay.

### Out of scope

- Jira Cloud, GitLab issues, Azure Boards.
- GitHub Projects fields (status columns, custom fields) beyond the issue's open or closed state.

### Open questions

- Unverified against a live GitHub (marked in `docs/api-notes.md`): the shape of `parent_issue_url` (`…/repos/{owner}/{repo}/issues/{number}`), from which the parent's key is read.
