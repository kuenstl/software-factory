# GitHub: setup guide

With the GitHub providers (REQ-017, REQ-018, ADR-0019) the factory reads its tickets
from GitHub Issues on a Projects board, pushes branches and opens pull requests on
GitHub, and can run agents in GitHub Actions. Each part is chosen on its own: Jira
tickets with GitHub code works too.

## What the factory does on GitHub

| When | What | Audit action |
| --- | --- | --- |
| Ticket sync | Reads the board's items in the pick-up columns (default `Todo`) | `tickets.sync` |
| Approval | Comments the spec on the issue, creates one sub-issue per rule, moves the card to `Ready` | `ticket.comment`, `ticket.subtask`, `ticket.move` |
| A run with the GitHub Actions executor | Pushes `factory-bundles/run-<id>` (only `bundle.zip`), dispatches the workflow, downloads `factory-out`, deletes the branch | `code.push`, `workflow.dispatch`, `code.delete-branch` |
| A successful run | Pushes `factory/<key>-<run>`, opens the pull request, comments it on the issue, moves the card to `In review` | `code.push`, `code.pull-request`, `ticket.comment`, `ticket.move` |
| Review | Posts accepted findings as review comments on the pull request's head commit | `code.comment` |

The factory never merges.

## 1. The token

The orchestrator uses one GitHub token, the secret `github-token`
(`secrets set github-token --expires …`; docs/deploy-windows.md). A fine-grained
personal access token or a GitHub App installation token for the repository with:

- **Contents:** read and write (pushes, the bundle branch, deleting it)
- **Issues:** read and write (comments, sub-issues)
- **Pull requests:** read and write
- **Actions:** read and write (dispatch, runs, artifacts)
- **Projects:** read and write on the board's owner (organisation or user)

For git over HTTPS the token is the password. The user is `Factory:GitHub:GitUser`:
`x-access-token`, which GitHub documents for app installation tokens. For a personal
access token, set it to the token owner's login if GitHub refuses the push
(**unverified** whether any user name works with a PAT).

## 2. The board

A Projects (v2) board with a single-select field `Status` and the columns the
factory uses: the pick-up columns (`Todo`), `Ready` and `In review`. Other columns
are fine. Issues of other repositories, draft issues and pull requests on the
board are ignored.

Write the acceptance criteria into the issue body under a heading
`## Acceptance criteria`, one bullet each.

## 3. The workflow (only for the GitHub Actions executor)

1. Copy `github/factory-ai-run.yml` to `.github/workflows/factory-ai-run.yml` on the
   default branch. `.github/` is a protected path of every run type, so an agent can
   never change it.
2. Add the repository secret **`COPILOT_GITHUB_TOKEN`**: a token of an account with a
   Copilot licence. The orchestrator does not hold it.
3. Optional: the repository variable **`FACTORY_RUNNER`** with a runner label, e.g.
   `self-hosted`; default `ubuntu-latest`.

The workflow:
- checks out with its own `GITHUB_TOKEN`, without keeping it in the git config;
- installs Copilot CLI 1.0.112;
- runs the same agent script as the TeamCity executor (REQ-014 AC12): clean tree,
  CLI rules, no network for the agent, tests without the Copilot token;
- uploads `factory-out`.

## 4. Configure the orchestrator

```json
"Factory": {
  "Providers": { "Tickets": "GitHub", "Code": "GitHub" },
  "GitHub": {
    "Owner": "acme",
    "Repository": "thermostat",
    "KeyPrefix": "THERMOSTAT",
    "Project": { "OwnerType": "organization", "Number": 3, "PickUp": [ "Todo" ], "Refined": "Ready", "InReview": "In review" },
    "Actions": { "Enabled": true, "Workflow": "factory-ai-run.yml", "Ref": "main" }
  }
}
```

`BaseUrl` (`https://api.github.com`), `GraphQlUrl` and `GitUrl` (`https://github.com`)
are defaults. Startup names a missing owner, repository or board number, and an
`http://` URL.

## Things to know

- **Hosted runners run your code on GitHub's machines** (RISK-006). The bundle holds
  the spec and the prompt, never a token or a hidden scenario. While the bundle
  branch exists (minutes), anyone who can read the repository can read it.
- The tests in the workflow run with the runner's network; the agent itself has none.
- Artifacts are downloaded from GitHub's storage URL without the token.
- Check after the first run: the dispatch returned a run id (`return_run_details`),
  the bundle branch is gone, the card moved, and the run's log shows no token.
