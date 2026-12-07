# ADR-0019: GitHub as built-in providers selected by configuration; Actions runs get their bundle from a branch

- **Status:** Accepted
- **Date:** 2026-11-23
- **Requirements:** REQ-017, REQ-018, REQ-014, QUAL-001, QUAL-006; RISK-006

## Context

The brief left GitHub-hosted repositories, GitHub-hosted runners and a plugin system
out of scope. After milestone 9 the product owner decided otherwise: teams on
**github.com** should use GitHub Issues with a Projects board, GitHub pull requests
and GitHub Actions, GitHub-hosted runners included. The providers should be
chosen by configuration. Asked what "plugin" should mean, they chose
configuration-selected built-in providers, not assemblies loaded at runtime.

## Decision

- **Providers, not plugins.** `Factory:Providers:Tickets` (`Jira` | `GitHub`) and
  `Factory:Providers:Code` (`Bitbucket` | `GitHub`) pick built-in implementations of
  the existing ports. The TeamCity and the GitHub Actions executors are enabled
  separately. No code is loaded from outside the factory, so the token rules stay as
  they are.
- **Two new ports.** `ITicketBoard` moves a ticket's card to the column configured
  for "refined" and "in review"; `NoBoard` serves Jira. `IWorkflowService` publishes
  a bundle branch, dispatches a workflow, reads a run and downloads its artifact;
  `NoWorkflows` is the default. Both have in-memory fakes, and all their writes go
  through the `OutboundWriter`.
- **System-neutral audit actions.** `ticket.*`, `code.*`, `build.trigger`,
  `workflow.dispatch`, with the provider in the details. The writer's methods are
  named the same way (`CommentOnTicketAsync`, `PushCodeBranchAsync` …).
- **GitHub clients over REST and GraphQL.** Issues, comments, sub-issues
  (`parent_issue_id`), branches, pulls, the diff media type and review comments are
  REST, verified against GitHub's OpenAPI description. The Projects board is GraphQL
  (items, the single-select Status field, `addProjectV2ItemById`,
  `updateProjectV2ItemFieldValue`). One HTTP client carries the API version, a
  User-Agent and the `github-token`, and follows no redirects, so the token never
  reaches artifact storage. Git over HTTPS takes the token as the Basic password.
- **Bundles travel by branch, not by link.** A one-time link would need the
  orchestrator reachable from github.com's runners. Instead the orchestrator pushes
  the zip to `factory-bundles/run-<id>`, and the workflow checks it out with its own
  read-only `GITHUB_TOKEN`. The branch is deleted when the run ends. The zip and
  the agent script are the TeamCity executor's, and so are the result rules
  (`AgentArtifacts`).
- **The workflow holds no orchestrator token.** `permissions: contents: read`,
  `persist-credentials: false`, the Copilot token only from the repository secret
  `COPILOT_GITHUB_TOKEN`.
- **The run id comes from the dispatch** (`return_run_details`), not from searching
  the run list.

## Consequences

- With GitHub-hosted runners the bundle (spec, prompt, impact files) and the agent's
  work run on GitHub's machines, and anyone who can read the repository can read
  the bundle branch while it exists (RISK-006).
- The Ticket key of a GitHub issue is `<prefix>-<number>`; branch names and reports
  use it like a Jira key.
- GitHub Enterprise Server needs only other URLs, but it is not tested.
