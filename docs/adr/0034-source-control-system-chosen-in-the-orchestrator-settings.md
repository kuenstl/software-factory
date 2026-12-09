# ADR-0034: The source control system is chosen in the orchestrator's settings

- **Status:** Accepted; naming superseded by ADR-0035
- **Date:** 2026-12-09
- **Requirements:** REQ-032, REQ-015, REQ-021, QUAL-005

## Context

The factory was built for Bitbucket Data Center (REQ-015). Teams on github.com or GitHub
Enterprise Server want the same factory. `ISourceControl` and `ISourceMirror` already describe
what the factory needs without Bitbucket's words, apart from names (`RepositoryRef.ProjectKey`,
`Factory:BitbucketProjectKey`, the audit actions `bitbucket.*`). The git plumbing (pusher, mirror,
isolation) is the same for both systems; only the clone URL and the form of the token header differ.

Two places could hold the choice: the team's `factory/` folder (read for every run, REQ-010) or
the orchestrator's settings (`appsettings.json`, read once at start, beside base URLs and secret names).

## Decision

- `Factory:SourceControl` (`Bitbucket`, the default, or `GitHub`) in the orchestrator's settings
  picks the client behind `ISourceControl` and the clone URL of the source mirror. Only the
  chosen system is bound, validated and guarded by the leak check.
- `GitHubClient` speaks the GitHub REST API (`Factory:GitHub`); pushes and the mirror use the
  same `GitCliPusher`, `GitRunner` and `GitSourceMirror` (moved to `Factory.Connectors/Git`).
  `GitConnectorOptions` holds the shared git settings and the per-system `Authorization` header:
  Bitbucket a bearer token, GitHub Basic auth with the token as password.
- Names stay: `Factory:BitbucketProjectKey`/`BitbucketRepositorySlug` are the GitHub owner and
  repository, and the audit actions keep their `bitbucket.` prefix, so existing settings, entries
  and filters stay valid. Demo mode keeps its one fake.

## Alternatives

- **The choice in `factory/`.** Rejected: the connectors, their URLs and tokens are wired once at
  start, the folder is changed by participants in a pull request and read per run, and a run could
  not switch systems halfway.
- **Renaming to vendor-neutral names now** (`Factory:Repository:Owner`, `scm.push`). Deferred: it
  breaks every installed configuration and stored audit entries for a cosmetic gain.
- **Octokit.** Rejected: six calls do not need a dependency, and the existing `RestCalls`
  plumbing gives the same error mapping as the other clients.

## Consequences

- A GitHub team changes three settings and stores `github-token`; no code changes.
- GitHub Issues and GitHub Actions can follow the same pattern (`Factory:IssueTracker`,
  `Factory:BuildServer`) when a team needs them.
- The Bitbucket-flavoured names (`BitbucketProjectKey`, `bitbucket.*`, the UI's "Bitbucket" labels)
  read oddly for a GitHub team until they are renamed.
