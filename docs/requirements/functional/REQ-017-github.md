## REQ-017: GitHub as tickets, code and AI builds

- **Status:** Implemented
- **Milestone:** 10 (decided by the product owner after milestone 9; ADR-0019)
- **Rationale:** Teams on github.com want the same factory with GitHub Issues and a Projects board, GitHub repositories and pull requests, and GitHub Actions for AI runs.

### User story

As a team on github.com, I want to use GitHub Issues with a Projects board, GitHub pull requests and GitHub Actions instead of Jira, Bitbucket and TeamCity, so that the factory fits where our work already is.

### Acceptance criteria

1. **Tickets.** The GitHub issue tracker reads the issues of one repository that are on one Projects (v2) board in one of the configured pick-up columns of its single-select Status field. A ticket's key is `<KeyPrefix>-<issue number>` (prefix configurable, default the repository name in capitals). Its description is the issue body; its acceptance criteria are the bullets under a heading named "Acceptance criteria" in the body. Comments are the issue's comments.
2. **Writes to tickets.** The spec comment is an issue comment; each sub-task is a new issue created as a sub-issue of the ticket (`parent_issue_id`) and added to the board.
3. **Board.** When a refinement is approved the ticket's card moves to the configured "refined" column, and when the factory opens its pull request to the "in review" column. An empty column name means no move. Moves go through the audited write path.
4. **Code.** The GitHub source control lists branches, pushes factory branches with git over HTTPS (token as HTTP Basic password, never on a command line), opens pull requests, reads their diff, and posts general and line comments (a line comment on the pull request's head commit, right side). A pull request's id is its number. The source mirror clones the GitHub repository the same way.
5. **AI runs.** The GitHub Actions executor pushes the run's bundle zip to a branch `factory-bundles/run-<id>` of the repository, dispatches the workflow `github/factory-ai-run.yml` (copied to `.github/workflows/`) with the run id and that branch as inputs, reads the run id from the dispatch response, polls the run, downloads its `factory-out` artifact, and deletes the bundle branch. The orchestrator needs no inbound connection. Statuses follow the TeamCity executor's rules (REQ-014 AC9, AC13).
6. **The workflow** runs on a configurable runner (default `ubuntu-latest`, GitHub-hosted runners allowed), with `permissions: contents: read`, checks out without persisting credentials, installs Copilot CLI 1.0.112, gets the Copilot token only from the repository secret `COPILOT_GITHUB_TOKEN`, runs the agent script of REQ-014 AC12 and uploads `factory-out/`.
7. **Tokens.** The GitHub token (`github-token`) stays in the orchestrator, like the Jira, Bitbucket and TeamCity tokens; the workflow never receives it (it uses its own `GITHUB_TOKEN` to check out).
8. **Demo mode** keeps working without GitHub: the board and the Actions runs have in-memory fakes; the demo offers the GitHub Actions executor against a simulated runner.

### Business rules

- The API version header is `X-GitHub-Api-Version: 2026-03-10`; REST and GraphQL use `Authorization: Bearer <token>`.
- An issue that is a pull request, or a board item that is a draft issue or from another repository, is not a ticket.

### Out of scope

- GitHub Enterprise Server (the API URLs are configurable, but it is not tested).
- Merging; the factory never merges.

### Open questions

- None.
