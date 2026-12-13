## REQ-nj7d: Fix accepted review findings

- **Status:** Implemented
- **Milestone:** 10
- **Rationale:** After a reviewer accepts findings on the review board, posting them as comments is the only thing the factory does with them (REQ-007 AC12): someone still has to change the code by hand. The factory already writes, guards and verifies patches; with one button it should address the findings a person accepted, on the same pull request, under the same rules as any run (ADR-wkm7).
- **Gherkin:** `Acceptance/Features/ReviewFix.feature`, `Acceptance/Features/PatchGuard.feature` (AC12)
- **Tests:** `Configuration/FactoryConfigLoaderTests`, `Connectors/Contracts/SourceControlContract`, `Connectors/GitCliPusherTests`, `Review/ReviewFixTests` (AC10), `Runs/PatchGuardTests` (AC12), `Bundles/BundleStoreTests` (AC11), `Executors/FakeExecutorTests`, Vitest `ui/src/lib/review-fix.test.ts`
- **Implementation:** `factory/run-types.yaml`, `factory/prompts/fix-review/v1.md`, `factory/prompts/fix-review/v2.md`, `Factory.Core/Guard/PatchGuard.cs`, `Factory.Core/Configuration/*`, `Factory.Core/Bundles/*`, `Factory.Core/Ports/ISourceControl.cs`, `Factory.Core/Outbound/OutboundWriter.cs`, `Factory.Core/Review/ReviewFix.cs`, `Factory.Connectors/Git/GitCliPusher.cs`, `Factory.Connectors/Bitbucket/BitbucketClient.cs`, `Factory.Connectors/GitHub/GitHubClient.cs`, `Factory.Connectors/Fakes/InMemoryBitbucket.cs`, `Factory.Executors/Fake/FakeExecutor.cs`, `Factory.Web/Hosting/DemoSourceMirror.cs`, `Factory.Web/Hosting/NightRunner.cs`, `Factory.Web/Hosting/RunPlanningService.cs`, `Factory.Web/Hosting/ReviewService.cs`, `Factory.Web/Api/ReviewEndpoints.cs`, `ui/src/lib/review-fix.ts`, `ui/src/routes/review/+page.svelte`

### User story

As a reviewer, I want the factory to fix the findings I accepted on its pull request, so that I review a corrected change instead of rewriting it myself.

### Acceptance criteria

1. `run-types.yaml` names the run type of review fixes with the top-level key `reviewFixRunType` (the demo configuration: `fix-review`, prompt `prompts/fix-review/v1.md`). Without the key the board offers no fix. A key that names no run type, a run type at autonomy other than `pull-request`, or one with `issueTypes` is a configuration problem.
2. When a pull request the factory opened has accepted or posted findings that no review fix has addressed, its post bar offers "Fix N accepted findings" next to posting. Pressing it starts one review fix run for the pull request's ticket: the review fix run type, its default prompt version, the first configured executor, the refinement and plan of the run that opened the pull request. It counts toward `maxRunsPerNight`. It is refused while a review fix run of the same pull request is planned or running, when the pull request has no factory run, and when no finding is left to fix. The start is audited (`review.fix`) with the findings it takes.
3. The run's bundle holds the ticket, the approved spec and plan, the pull request's diff and the findings it takes (file, line, severity, category, reason). The diff and the findings enter the prompt only as delimited untrusted data (QUAL-004). The agent may leave a finding unchanged and say why in its run report's open questions.
4. The run's workspace and its verification checkout are the pull request's head commit recorded when the fix started, read through the source mirror. The patch guard checks the patch with the protected paths of the review fix run type and of the run type that opened the pull request. Verification runs the test command and the hidden scenarios as for any run (REQ-013).
5. A verified patch is pushed as one new commit on the pull request's branch whose parent is the head commit the run started from. It is pushed only while the branch is still at that commit; otherwise nothing is pushed and the run fails ("the branch changed"). The factory never force-pushes, never creates another branch or pull request for a review fix, and pushes through the single audited write path (`scm.push`, QUAL-006) with the token leak check. The ticket gets one comment naming the pull request and the commit.
6. After the push the factory reviews the pull request again (REQ-007 AC11). The accepted findings the run took become "Fixed" ("Fix pushed in run N") and are no longer posted; a posted finding stays posted and names the run. A review fix run that does not push leaves its findings as they were, so the button is offered again.
7. The post bar shows the latest review fix run of the pull request with its state (planned, running, pushed, failed) and a link to its run page. The run page says that the run is a review fix and links the run that opened the pull request (REQ-006). Review fix runs count as rework in the metrics (REQ-035).
8. The API offers `POST /api/review/pull-requests/{id}/fix` (202 with the run, 409 with the reasons it is refused) and names, per board entry, whether a fix can start and its latest review fix run; per finding, the review fix run that took it (REQ-019).
9. Demo mode runs the whole loop without customer systems (QUAL-003): the in-memory source control adds the commit to the branch and gives the pull request's combined diff, the demo source mirror checks out the pull request's head, and the FakeExecutor has a canned fix patch for ACME-101.
10. **The factory's acceptance files are not the agent's to fix.** A finding on a path that grades the pull request's runs (the feature files the pull request carries and the stored step definitions, REQ-qj87 AC9) is not left to fix: a review fix does not take it, its count is not on the button, and the post bar says how many accepted findings are about those files and that a person changes them on the branch. When every accepted finding is about them, the fix is refused ("about the factory's acceptance files"). The patch guard still rejects a patch that changes them (ADR-xwk5).
11. **The agent is told which files are the factory's.** The prompt placeholder `{{acceptanceFiles}}` lists the paths of AC10, one per line. The demo configuration's `fix-review` v2 prompt names them as files not to change, and says to keep the signatures of the spec's code seam (REQ-qj87 AC4) when a finding asks for a rename, writing the conflict into the run report's open questions instead.
12. **The pull request's own tests may change.** A review fix whose patch removes assertion lines from a test file the pull request added (new against the base branch in the pull request's diff) gets a flag (REQ-012 AC5) instead of a rejection: a reviewer's finding may ask for it, and those tests never guarded the base branch. A test file the base branch has keeps the rejection.

### Business rules

- A finding is left to fix when it is accepted or posted and no review fix run that pushed has taken it.
- The branch's head is read from the source control when a person starts the fix and stored with the run; the run checks it again when it starts, and the push must still find it.
- The run's result names the pull request and its branch, as the run that opened it; the board and the review still take the run that opened the pull request (not a review fix) as the pull request's run.

### Out of scope

- Fixing findings nobody accepted, or a pull request the factory did not open.
- A limit on attempts: every fix is started by a person.
- Merging. The framework never merges.

### Open questions

- None.
