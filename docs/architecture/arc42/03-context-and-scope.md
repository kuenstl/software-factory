# 3. Context and scope

## Business context

| Partner | In | Out |
| --- | --- | --- |
| Developer (browser) | Refinement answers, context files, new features, run plans, review decisions | UI pages: the latest runs, metrics |
| Jira Data Center | Tickets, issues added as context | New feature issues, sub-tasks, comments |
| Bitbucket Data Center or GitHub (`Factory:SourceControl`, ADR-0034) | Repository, pull request diffs, GitHub issues added as context (REQ-037) | Branches, pull requests, line comments |
| TeamCity or GitHub Actions (`Factory:BuildServer`, ADR-0035) | Build state, result artifacts | Agent builds (BuildAgentExecutor) |
| GitHub Copilot (SDK / CLI) | Agent answers, patches | Prompts with delimited data, never customer tokens |

## Technical context: the trust boundary

```
 Jira / Bitbucket / TeamCity  <── tokens ──  Orchestrator (Factory.Web)
                                               │  bundle + workspace only
                                               ▼
                                            Executor ── patch, report ──> Orchestrator
                                                                          (patch guard, verify, push)
```

The orchestrator is the only component with Jira, Bitbucket and TeamCity
tokens. Executors receive a context bundle and a workspace and return a
patch; they never push. Hidden scenarios never cross the boundary.

The BuildAgentExecutor runs inside the orchestrator; across the boundary, the
TeamCity build gets only a one-time bundle link and the Copilot token (as a
password parameter), and returns its result as artifacts (ADR-0015, ADR-0016).
