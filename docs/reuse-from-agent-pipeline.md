# Reuse from agent-pipeline

What milestone 1 ported from [`kuenstl/agent-pipeline`](https://github.com/kuenstl/agent-pipeline)
(read-only reference, commit `0e49d28`), and what changed. Concepts and data
shapes only: the Cloudflare Worker, Durable Object, browser storage,
Artifactory and the deterministic agent mocks stay behind.

## Ported in milestone 1

| From (agent-pipeline) | To (software-factory) | What changed |
| --- | --- | --- |
| `src/lib/application/ports.ts` — `IssueTracker` | `Factory.Core/Ports/IIssueTracker.cs` | Async C#. Only what the factory needs: list, get, comment, create sub-task. Dropped create/update/transition/links (the factory does not manage Jira workflow). `featureFiles` and `implementationPlan` are not Jira fields here: specs and hidden scenarios live in `Refinement`. |
| `ports.ts` — `SourceControl` | `Factory.Core/Ports/ISourceControl.cs` | Takes a `RepositoryRef` (project + slug). `pushCommit(breaksTests)` became `PushBranchAsync(patch)`: the orchestrator pushes an executor's patch. Added `GetPullRequestDiffAsync` and anchored `AddPullRequestCommentAsync` for the risk-based review. Dropped approve/merge/assign/AI-review: merge policy belongs to Bitbucket, never auto-merge. |
| `ports.ts` — `BuildServer` | `Factory.Core/Ports/IBuildServer.cs` | Trigger with parameters, get build, list/download artifacts (BuildAgentExecutor). Dropped `pollFinished`/build steps; the fake advances builds explicitly (`Start`, `Finish`). |
| `ports.ts` — `ImplementationAgent` | `Factory.Core/Execution/IExecutor.cs` | Replaced by the brief's `IExecutor` contract (bundle + workspace → `ExecutionResult`). |
| `ports.ts` — `CodeReviewer` | `Factory.Core/Review/Reviewer.cs` (`IHunkReviewer`) | Reviews one hunk per fresh session instead of a whole revision, returns a classification and line findings; two passes are compared by `ReviewRules.Agree`. The simulated reviewer became `DemoHunkReviewer`, which derives its findings from the hunk and the spec instead of a script. |
| `ports.ts` — `ArtifactRepository` | — | Dropped, as the brief says. |
| `ports.ts` — `ActivityLog` | `Factory.Core/Audit/IAuditLog.cs`, `Factory.Persistence/EfAuditLog.cs` | Became the persistent audit log (actor, action, target, details). |
| `ports.ts` — `Clock` | .NET `TimeProvider` | The built-in abstraction; tests use `FixedTimeProvider`. |
| `src/lib/domain/model.ts` — `Issue`, `IssueComment`, `PullRequest`, `Build` | `Factory.Core/Ports/*` records | Immutable records with the subset the factory reads. |
| `src/lib/infrastructure/mock/jira.ts`, `bitbucket.ts`, `teamcity.ts` | `Factory.Connectors/Fakes/InMemory*.cs` | Thread-safe (lock) for Blazor Server and the scheduler. Deterministic as before: Bitbucket commit ids are SHA-1 of content instead of counters. Unknown keys throw `KeyNotFoundException`. |
| `src/lib/infrastructure/mock/demo-content.ts`, `policy.ts` — project `ACME`, thermostat domain | `Factory.Connectors/Fakes/DemoData.cs`, `samples/demo-repo` | Kept the `ACME` project and the thermostat theme; new tickets sized for a small C# library (night mode, safe range, low battery, firmware version). ACME-104 carries a prompt-injection line on purpose (QUAL-004). Repository `ACME/thermostat` instead of `ACME/firmware`. |
| `AGENTS.md`, `templates/requirement-template.md`, `templates/feature-template.feature` | `AGENTS.md`, `templates/` | Same requirements-first workflow, much shorter; details moved to `docs/`. |
| `docs/requirements/` (README, index, `functional/REQ-*.md`, quality requirements, traceability, glossary) | `docs/requirements/` | Same structure and lifecycle; new IDs from REQ-001 for this product. No arc42 set at first (one `docs/architecture.md` plus ADRs); arc42 since ADR-0024. |
| `docs/adr/` (template, README index) | `docs/adr/` | Same format; new decisions ADR-0001…0006. |
| `scripts/check-requirements-traceability.sh`, `scripts/check-adr-index.sh` | `tests/Factory.Tests/Documentation/DocumentationTests.cs` | Same checks (one row per requirement in index and matrix, same status everywhere, known `@REQ` tags, ADR index) as xUnit tests, so they run on Windows with `dotnet test` (ADR-0005). Added: every `Implemented` requirement has a tagged feature. |
| `tests/architecture/layering.test.ts` | `tests/Factory.Tests/Architecture/ArchitectureTests.cs` | Checks project references and compiled assembly references; the key rule is now "Executors never reference Connectors". |

## Milestone 2

| From (agent-pipeline) | To (software-factory) | What changed |
| --- | --- | --- |
| `src/lib/server/tool-api.ts` (simulated Jira REST API 2, Bitbucket and TeamCity shapes) | `Factory.Connectors/Jira`, `Bitbucket`, `TeamCity` DTOs and `tests/.../Connectors/Recorded/*.json` | Not copied: the shapes were re-derived from the vendors' OpenAPI specs and references (docs/api-notes.md). They agree with tool-api.ts on the basics (`key`, `fields.summary`, `fields.status.name`, Bitbucket `fromRef`/`toRef`, TeamCity `state`), and Jira's timestamp format `…T09:00:00.000+0000` matches. tool-api.ts served read-only GETs; the clients also write. |

## Milestone 5

| From (agent-pipeline) | To (software-factory) | What changed |
| --- | --- | --- |
| `src/lib/domain/gherkin.ts`: `parseExample`, `featureFileNames`, slugify, scenario titles | `Factory.Core/Refinement/GherkinExamples.cs` | C#, same rules (Given, then When, then Then; and/but become And). Feature files carry the ticket tag, the rule in the title and the "why" as description; `ß` becomes `ss` in slugs. |
| `src/lib/application/refinement-chat.ts`: steps idea → benefit → rules → examples per rule → plan, prefilled proposals | `Factory.Core/Refinement/RefinementConversation.cs`, `RefinementDraft.cs` | Pure state machine as before; no persona or estimate step; the plan step collects impact files. Proposals come from `IRefinementAgent` instead of canned suggestions (demo agent keeps curated ones). |
| `src/lib/domain/rules.ts`: `definitionOfReady` | `RefinementDraft.DefinitionOfReady` | The product owner's Definition of Ready (why, at least one rule, every rule an example, at least one impact file); no estimate. |
| `buildStories` (one story per rule) | One Jira sub-task per plan task on plan approval (ADR-d6mj; per rule until then) | Sub-tasks under the ticket instead of new stories under an epic. |

## Planned for later milestones

| From | To | Milestone |
| --- | --- | --- |
| `src/lib/domain/rules.ts` (`definitionOfReady`, `definitionOfDone`, `mergeChecks`, `slugify`) | Spec approval gate, review-board advisory checks, branch naming | 5–7 |
