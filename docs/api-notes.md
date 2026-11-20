# API notes

What was verified about each external API, and where. Code that relies on
anything not listed here is marked `// UNVERIFIED:` (AGENTS.md rule 2).

## Milestone 1

No external API is called yet. The ports in `src/Factory.Core/Ports/` are
the factory's own abstractions; the fakes implement those, not the wire
format. Field names in the fakes (e.g. issue `key`, `summary`, `status`,
pull request `fromRef`/`toRef` as `FromBranch`/`ToBranch`, TeamCity build
`state` queued/running/finished) follow agent-pipeline's simulated shapes
and are **not yet checked** against the real APIs.

To verify in milestone 2 (with a link to the documentation for each):

| System | Calls needed | Port method |
| --- | --- | --- |
| Jira DC REST API 2 | search issues of a project; get issue; add comment; create sub-task | `IIssueTracker` |
| Bitbucket DC REST API 1.0 | list branches; list/get/create pull requests; get PR diff; add (line) comment | `ISourceControl` |
| Bitbucket DC (git) | push a branch with one commit (git over HTTPS with the orchestrator's token, not REST) | `ISourceControl.PushBranchAsync` |
| TeamCity REST | trigger build with parameters; get build; list and download artifacts | `IBuildServer` |
| Jira DC | where acceptance criteria live (custom field vs. description section) — customer-specific | `Issue.AcceptanceCriteria` |

## GitHub Copilot SDK

Not used yet. A NuGet package `GitHub.Copilot.SDK` exists (latest stable seen
on nuget.org on 2026-11-19: 1.0.34). Its types, session API, hooks and
permission callbacks are verified in the milestone 4 spike before any code is
written against them.

## Copilot CLI

Not used yet. Flags (`-p`, `--no-ask-user`, `--allow-tool`, `--deny-tool`)
are verified against the installed CLI in milestone 8.
