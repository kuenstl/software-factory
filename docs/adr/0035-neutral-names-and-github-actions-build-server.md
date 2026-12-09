# ADR-0035: Vendor-neutral names, and GitHub Actions as a build server

- **Status:** Accepted
- **Date:** 2026-12-09
- **Requirements:** REQ-032, REQ-033, REQ-014, QUAL-001, QUAL-006
- **Supersedes:** the "Names stay" point of ADR-0034

## Context

ADR-0034 let a team keep its repository on GitHub but kept Bitbucket and TeamCity names
(`Factory:BitbucketProjectKey`, audit actions `bitbucket.*`, the `teamcity` executor). A GitHub
team reads them as wrong, and the team also wants its AI builds on GitHub Actions instead of
TeamCity. The executor that queues a build, waits and reads artifacts (ADR-0015) does not depend on
TeamCity apart from one thing: TeamCity takes the Copilot token as a hidden password parameter,
while `workflow_dispatch` inputs are plain values shown with the run.

## Decision

- **Names.** The repository is `Factory:Repository:Owner`/`Name`. The executor is `build-agent`
  (`BuildAgentExecutor`, `Factory:Executors:BuildAgent`), the agent script moves to `agent/`, the
  writer's methods and the audit actions are `scm.*` and `build.*`, and the UI says "Source control",
  "Build server" and "the pull request". The orchestrator refuses to start while an old key is set,
  naming the new one; a migration moves planned runs from `teamcity` to `build-agent`. Old audit
  entries keep their names: the audit log is append-only.
- **Build server.** `Factory:BuildServer` (`TeamCity`, the default, or `GitHubActions`) picks the
  client behind `IBuildServer`. `GitHubActionsClient` dispatches a workflow, which answers with the
  run id, polls the run, cancels it and reads the files of its artifact zips under the artifact's name.
- **The token.** On GitHub Actions the executor sends no password parameter
  (`SendCopilotToken = false`), and the client refuses one. The Copilot token is the repository
  secret `COPILOT_GITHUB_TOKEN`, given only to the agent step of `github-actions/factory-ai-run.yml`.
  The job's `GITHUB_TOKEN` can only read the repository, and the checkout does not keep it.

## Alternatives

- **Accepting the old keys as aliases.** Rejected: two names for one setting hide which one wins, and
  a refusal that names the new key costs one edit per installation.
- **Rewriting old audit entries.** Rejected: the audit log is evidence and is append-only.
- **Passing the Copilot token as a dispatch input.** Rejected: inputs are shown with the run and
  are not masked (REQ-014 AC2).
- **Finding the run by listing runs after a dispatch.** Not needed: the documented dispatch response
  carries `workflow_run_id`; listing would race with other dispatches.

## Consequences

- One executor serves both build servers; TeamCity setups change one settings key.
- The Copilot token on GitHub Actions is held by GitHub, not by the orchestrator, so rotating it is
  done in the repository's settings.
- The runner must reach the orchestrator's `OrchestratorUrl`: in practice a self-hosted runner.
