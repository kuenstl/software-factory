# 6. Runtime view

## Refinement (REQ-002, ADR-0012, ADR-0044)

1. The developer opens a ticket; `RefinementConversation` walks the steps idea, why, rules, examples per rule (ADR-0048: no plan step; the Plan station finds the files). Each rule is a name and an EARS sentence (`EarsRequirement`, REQ-038, ADR-0052). A draft sent back with a reason returns to the rules step (ADR-0049). On request, or in real mode on its own, the draft's hidden scenarios run on a clean checkout of the mirror's head; a draft that would change nothing is not approved (ADR-0050, ADR-mj3n, see below).
2. For each step `IRefinementAgent` may first grill: a round of numbered questions with recommended answers, at most 3 rounds per step; a question that is a real trade-off may also offer up to two alternatives with their consequences (ADR-k2d5). The developer answers them line by line ("yes" accepts) or moves on, which leaves them as open questions.
3. Then the agent proposes the step's answer; the developer confirms or edits it. The draft is built only from confirmed answers and lists the decisions and open questions; every open question must be answered before approval.
4. Approval checks the Definition of Ready, then `OutboundWriter` creates one comment with the spec. Sub-tasks are not written here: the plan's approval writes them (see "Approving a plan", ADR-d6mj). The comment carries the visible feature files; the hidden ones stay in the refinement (ADR-0052).
5. Context (REQ-037, ADR-0045, ADR-0046): the developer adds a text, PDF or Word file, a Jira issue or a GitHub issue (`IGitHubIssues`). The orchestrator reads the issue with its own token, or the text of a PDF or Word document (`DocumentText`), and stores a snapshot; each turn's prompt carries every item as delimited untrusted data. While the agent asks, it asks the current step again.
6. A new feature (REQ-037) is a refinement without a ticket. It starts with the developer's first message in the chat; the agent names it once the idea is accepted (ADR-0058). Its approval first creates the Jira issue (`OutboundWriter.CreateJiraIssueAsync`), saves the key, syncs it as a ticket, and then continues with step 4 on that issue.
7. Starting over (REQ-002 AC32, AC33, ADR-gzq6) clears the conversation and the draft and keeps the context. The first read of the code is kept in the answers with a hash of the base branch's head, the ticket's text and the context; while that hash still matches, starting over takes its lists again instead of asking the agent to read, so it costs one agent turn. Discarding (AC34) deletes the refinement unless it is approved or an approval wrote to the tracker; it writes nothing to the tracker and is audited.
8. "Withdraw approval" sends `POST /api/refinements/{id}/unapprove` (REQ-002 AC36, ADR-r836). `RefinementService.UnapproveAsync` refuses while the ticket's plan is approved or a run of the ticket has not ended, then makes the refinement a draft again, clears the spec comment's id and stores who withdrew it, audited `refinement.unapprove`. Nothing is written to the tracker. The draft can be sent back to the chat; approving again writes a new spec comment that says it replaces the earlier one, and a new feature's issue is not created twice.

## The night (REQ-003 – REQ-006, REQ-011 – REQ-013, ADR-0013)

1. `NightScheduler` (a `BackgroundService`, 30-second timer) calls `NightRunner.TickAsync`; a tick starts at most `maxParallelRuns` due runs; with `night.waitForSharedFiles` it skips a run whose plan shares a file with another ticket's running run, open factory pull request or earlier waiting run (REQ-bzw6, ADR-c4wf).
2. Per run: `BundleStore` builds and validates the bundle → the executor returns a patch → `PatchGuard` checks it (a rejected patch is never built) → `GitVerifier` applies it to a clean clone, runs the tests and the hidden scenarios (for a run type with `verifyFailToPass`, the hidden scenarios first run on the unpatched clone and must fail there, REQ-027; for one with `verifyPassToPass`, the hidden scenarios and the patch's test files alone first run on the unpatched clone and must pass there, and the scenarios must still pass with the patch, REQ-022, ADR-yg8h); for one with `mutationTesting`, `StrykerMutationTester` then runs Stryker.NET on the changed source files and a score below `mutationThreshold` flags the run without failing it (REQ-bgg8, ADR-9x4h) → a failure category is assigned. A prompt that uses `{{runHistory}}` gets the last finished runs (REQ-029).
3. Critic rounds (REQ-mj26, ADR-z93g): for a run type with `criticRounds`, the verified patch is reviewed before anything is pushed, with the same hunks, tiers and two passes as the review station (`ReviewService.ReviewDiffAsync`). `CriticRules` routes each kept finding: high-risk zone or spec deviation to a person, minor or worse with medium or better confidence to a fix round, the rest stays a note. A fix round is a new bundle (`run-{id}-critic-{n}`, prompt `review/fix-critics.md`, findings and the change so far as untrusted data) for the same executor, on the base commit with the patch so far applied (`WorkspaceInfo.StartPatch`); its patch goes through the guard and verification again. A failed round, or a failed critics' review, is discarded and never fails the run; a round that changes tests or a public API ends the rounds. The rounds and the escalations are stored on the run's result and written into the pull request description.
4. Publishing (branch, pull request, Jira comment, review request) goes through `OutboundWriter` as actor `factory`.
5. The Implementation page lists the latest runs with their status and failure cause; each run's own page shows its summary (with the factory's reason when it failed), steps, test output, patch and trajectory (REQ-006 AC9, AC10). The metrics page rates all runs and compares A/B pairs (REQ-035, ADR-0043).
6. While a run runs, `NightRunner` reports its phases to `RunProgress` and passes it to the executor as `IExecutionProgress`, which reports its own phases, each trajectory line as written and the tokens so far. `RunProgress` keeps them in memory and announces the `progress` area on the `ChangeFeed` (a phase at once, lines at most once a second); the run's page reads `GET /api/runs/{id}` again, which carries them until the run's end is stored (REQ-006 AC11, ADR-0084).

## Risk-based review (REQ-007, ADR-0014)

1. After a pull request is opened (or on "Run AI review again"), the diff is split into hunks with their enclosing code.
2. Each hunk gets a tier: risk zone first, then the reviewer's tier, then size.
3. Two fresh reviewer passes (`IHunkReviewer`) see only the hunk, its context and the spec section; findings that agree are kept.
4. Accepted findings are posted as Bitbucket line comments through `OutboundWriter` on request, or automatically for the tiers named in `autoPost`. Each posted finding keeps the lines around it; a later review of the pull request marks it acted on when those lines changed (`FindingOutcome`, REQ-007 AC15, ADR-h9xg), and the metrics count posted findings acted on (REQ-035 AC10). A new finding that matches an escalation of the critic rounds carries why a person must decide.
5. "Fix N accepted findings" (`POST /api/review/pull-requests/{id}/fix`, REQ-nj7d, ADR-wkm7) plans a run of `reviewFixRunType` linked to the run that opened the pull request and records the branch's head. The night runner builds its bundle with the pull request's diff and the findings as untrusted data, starts from that head, guards the patch with both run types' protected paths, verifies it and pushes it as one commit on the pull request's branch (`ISourceControl.PushCommitAsync`, no force) only while the branch is still at that head. Then it reviews the pull request again; the findings the run took become Fixed. Findings on the factory's acceptance files (the feature folder, the stored step files, the generated project) are left to people and counted on the board; the prompt names those files, and a test file the pull request itself added may lose assertions with a flag instead of a reject (ADR-xwk5).
6. The board shows each file's notes from the agent's run report (`## Changes`, REQ-4gb8) as the agent's own account; the reviewer passes never get them.
7. Choosing a pull request on the board checks it against the current main (`GET /api/review/pull-requests/{id}/main`, REQ-s7r2): `GitMainCheck` clones the refreshed source mirror, applies the pull request's diff to its run's base commit, commits it and runs `git merge-tree --write-tree` against the base branch's head. The board shows up to date, behind and merging cleanly, behind with the conflicting files, or why it could not check. Nothing is pushed.

## TeamCity agent run (REQ-014, ADR-0015, ADR-0016)

The BuildAgentExecutor starts a build with a one-time bundle link; the agent
script reads everything it needs first, runs the Copilot CLI without network
tools, drops the token, runs the tests and returns the patch as artifacts.

## Writing a plan (REQ-034, ADR-0040, ADR-0076)

1. "Write plan" sends `POST /api/plans/{key}/write`. The endpoint passes the backend's stopping token, not the request's: closing the page does not stop the write.
2. `PlanningService.WriteAsync` begins a write in `PlanWritings` (waiting), takes the one-write-at-a-time lock, then reports each step (research, plan) before it starts that agent session. Every step announces the `plans` area on the `ChangeFeed`, so every open plan page reads `GET /api/plans/{key}` again, which carries the step and when it started.
3. `POST /api/plans/{key}/write/cancel` cancels the write's token: the agent session stops, nothing is saved, the audit log records `plan.cancel`, and the write request ends with a 409 that says so.
4. When the agent fails, `PlanWritings` keeps the reason for the plan page until the next write. A restart of the backend forgets the write; no plan was saved yet.

## Approving a plan (REQ-034 AC16, REQ-003, ADR-d6mj, ADR-0051)

1. "Approve and start" sends `POST /api/plans/{id}/approve`. `PlanningService.ApproveAsync` checks the five checks, then fixes the plan's sub-issues (`PlanSubIssues.For`: one per task, one per rule or none, as `factory/sub-issues.yaml` says, and none below `minTasks` tasks) on the plan and saves them.
2. `OutboundWriter.CreateJiraSubTaskAsync` writes each sub-issue without a key under the ticket; each key is saved as it is written, so approving again after a failure finishes the list without writing anything twice. Until then the plan cannot be edited.
3. The plan is marked approved and audited with the keys; `PlanApprovalService` then starts its run.
4. "Withdraw approval" sends `POST /api/plans/{id}/unapprove` (REQ-034 AC18, ADR-ky3x). `PlanningService.UnapproveAsync` refuses while a run of the plan is running, cancels a run of the plan that waits to start (its report marked read), and makes the plan a draft again, audited `plan.unapprove`. The written sub-issues and their keys stay on the plan, so approving again writes none.

## Checking a draft against today's code (REQ-002 AC22, AC35, ADR-0050, ADR-mj3n)

1. **Check against today's code** sends `POST /api/refinements/{id}/scenario-check` (or `/steps/rewrite`). As for a plan write, the endpoint passes the backend's stopping token: closing the page does not stop the check.
2. `RefinementService.CheckScenariosAsync` begins a check in `ScenarioCheckRuns` (waiting; a second check of the same draft is refused), takes the one-check-at-a-time turn, refreshes the mirror and lets the step writer write the missing steps (step 1 of 2), then runs the hidden scenarios on the commit (step 2 of 2). Each step announces `refinements`; every API answer with a refinement carries the check in progress and the last failure (an endpoint filter in `RefinementEndpoints`).
3. `POST /api/refinements/{id}/scenario-check/cancel`, sending the draft back, starting over and discarding cancel the check's token; nothing is stored. A failure is kept for the draft until the next check.
4. In real mode `AutomaticScenarioChecks` follows the change feed: once `refinements` has been quiet for `Factory:Scenarios:AutoCheckQuietSeconds`, it starts a check, as `factory`, of every draft with hidden scenarios and no current check, once per version of its hidden scenarios, and cancels a running check of older ones.
5. With `Factory:Scenarios:Hidden=false`, the default (REQ-038 AC10, ADR-xj9m), none of this runs: drafts have no hidden scenarios, the check is refused, `AutomaticScenarioChecks` stays idle, and the night runner verifies with an empty suite and pushes no acceptance commit.

## Startup

1. Apply EF Core migrations to `<DataDirectory>/factory.db` (demo mode: `<DataDirectory>/demo/factory.db`, ADR-0064). Real mode first moves a demo database from before ADR-0064 out of its way into `demo/` (ADR-0072).
2. Sync the configured Jira project's issues into `Ticket` snapshots; audit `tickets.sync`.
3. Serve the built UI at `/` and the JSON API under `/api` (REQ-019, ADR-0019, ADR-0028). Every endpoint requires an authenticated user (fallback policy); the UI's files and `/healthz` are anonymous, the UI's shell holds no data. API writes also need the `X-Factory-Request` header.

## Live updates (REQ-030, ADR-0032)

1. Every page's frame opens `GET /api/events` with `fetch` and its usual sign-in; the stream starts with `ready`.
2. A service or the night runner saves to the database. `ChangeFeedInterceptor` reads the entity types of the save before it runs and, once it succeeded, announces their areas (`tickets`, `refinements`, `runs`, `reviews`, `audit`) on the `ChangeFeed`.
3. Each open stream sends every area it has not sent yet as a `changed` event; areas that pile up are sent once.
4. The UI calls `invalidate('factory:<area>')`: only the loads that depend on that area (the navigation counts, the open page) read the API again.
5. Every `ready` reads everything again, the first one included, so a change between the page's load and the subscription is not lost. While nothing changes the backend sends `ping` every 15 s; when the stream breaks or stays silent for 45 s, the UI connects again after 1 s, doubling to at most 30 s. The stream ends when the backend stops.
