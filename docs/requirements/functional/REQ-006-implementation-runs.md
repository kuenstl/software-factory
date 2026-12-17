## REQ-006: Implementation runs

- **Status:** Implemented
- **Milestone:** 6
- **Rationale:** The team must see in one place how the unattended runs went and which of them need a person. The per-night morning report is replaced by this list of the latest runs and by the metrics page (REQ-035, ADR-0043).
- **Gherkin:** `Acceptance/Features/DemoNight.feature`, `Acceptance/Features/CopilotSdkExecutor.feature`, `Acceptance/Features/RunStart.feature`
- **Tests:** `Runs/RunListTests`, `Executors/ToolActivityTests`, `Executors/ClaudeCliRuntimeTests`, `Runs/UnplannedFilesTests`, `Runs/FailureReasonsTests`, `Runs/NightRunnerTests`, `Web/TrajectoryStoreTests`, `Web/RunProgressTests`, `Web/WebApiNightTests`, `Executors/FakeExecutorTests`, `Executors/CopilotSdkExecutorTests`, `Executors/BuildAgentExecutorTests`, `ui/src/lib/format.test.ts`, `ui/src/lib/trajectory.test.ts`, `ui/src/lib/run-report.test.ts`, `ui/e2e/demo-day.spec.ts` (Implementation)
- **Implementation:** `Factory.Core/Runs/RunList.cs`, `Factory.Core/Runs/UnplannedFiles.cs`, `Factory.Core/Runs/FailureCategories.cs`, `Factory.Core/Runs/FailureReasons.cs`, `Factory.Executors/Copilot/CopilotSdkExecutor.cs`, `Factory.Web/Hosting/RunQueries.cs`, `Factory.Web/Hosting/TrajectoryStore.cs`, `Factory.Web/Hosting/RunProgress.cs`, `Factory.Core/Execution/IExecutionProgress.cs`, `Factory.Web/Api/RunEndpoints.cs`, `Factory.Web/Hosting/NightRunner.Stop.cs`, `ui/src/routes/implementation/*`

### User story

As a team, I want one page that lists the latest runs with how each one stopped and what its checks found, and one page per run with what it did and why it stopped, so that we can read the failures and go on to the review board.

### Acceptance criteria

1. The page lists the latest 50 runs, newest first, with their status, pull request and, for a failed run, a cause category (context, prompt, spec, missing tests, infrastructure). When there are older runs, "Load older runs" adds the next 50 below them; the address keeps how far the list reaches (`/implementation?from=<run id>`), so a reload or a live update (REQ-030) keeps the older runs and loses none that started meanwhile.
2. Per run it shows: ticket, run type, prompt version, status, pull request or branch, cause category, hidden scenario score, test result, patch guard findings, and tokens.
3. Per run, the page shows how the run stopped (finished, failed, timed out, over budget, blocked with open questions, rejected by the patch guard, stopped), the number of steps the agent took, how long it ran, and its tokens out of the token budget of its run type as `factory/` sets it now.
4. A run's problems stand in its own row: a run with failed hidden scenarios or patch guard findings shows their number next to its state, with the details beneath it; no run looks clean while one of its checks failed.
5. The page is the Implementation stage (REQ-016 stage III) at `/implementation`: its heading is "Implementation". A summary counts the listed runs by state, planned and running apart.
6. From a run, the ticket opens its refinement and the pull request opens the review board; when pull requests wait for review, the page ends with a link to the review board. The page links to the metrics page (REQ-035) for A/B comparisons, findings and suggested improvements.
7. Without runs the page says so and links to the run planner.
8. Per run, the page and the pull request description name the files the patch changed that the approved plan does not list ("files outside the plan"): their number with the list. A run whose patch stays inside its plan shows none, and a run without plan files has nothing to compare against and shows none either.
9. Every run has its own page at `/implementation/<run id>`, opened from its row. Once the run has ended, the page shows what it did and why it stopped: the summary, the steps taken and the open questions of its run report, the test command and the end of its output, the patch, the patch guard findings, the failed hidden scenarios, and the end of the agent's trajectory. Before it has ended the page says so (and, while it runs, what it is doing: AC11). A failed or cancelled run's page offers "Run again" (REQ-003 AC11), and while nobody has marked its report as read, "Mark as read" (REQ-016 AC7).
10. A failed run says why in its summary, in words: an error of the executor or the factory with its message, a test command that failed with its counts, an agent that changed no file, a patch that did not apply, or a publishing step that failed. No failed run stands with only a category.
11. While a run is running its page shows what it is doing and follows it live (REQ-030, ADR-0084): the phase it is in (building the context bundle, updating the source mirror, the executor's own phases such as preparing the workspace, agent working, running the tests, waiting in the build queue, then checking the patch, verifying on a clean checkout, publishing), how long the run and the phase have run, the tokens so far out of the budget when the executor reports them, and the last 200 lines of the trajectory so far, shown as AC12 describes. A build-agent run shows the orchestrator's notes; its agent's trajectory arrives when the build ends. A planned run's page says it waits for a free slot. The progress is held in memory: after a restart of the backend the page says it is lost.
12. The run's page is laid out for reading, everything still as text only (QUAL-004): the summary, the steps taken and the open questions render their Markdown (`code`, **bold**, paragraphs). The test output folds under its result ("32 passed, 0 failed"), open when the run did not succeed, with passed lines in green and failed lines in red. The patch shows one fold per file with its path, how it changed (added, deleted, renamed) and its +/- counts, its hunks syntax highlighted as on the review board (REQ-026 AC9); a patch of up to three files opens whole, a larger one lists its files folded, and the raw patch is one fold away. The trajectory lists the agent's messages as Markdown with highlighted code; each run of tool calls between two messages folds into one row that names the tools, the denied calls and the tokens so far, and lists each call in one row: the tool, then its highlighted shell command, or the pattern a search looked for and its path. The trajectory records a path inside the workspace relative to the repository; a long path wraps only between its folders; errors and a stop that is not a normal finish stand out in red. A line above counts the messages, tool calls, denied calls and errors; "Expand all" and "Collapse all" open and close every fold, and the raw lines are one fold away. While the run runs the list stays at its end unless the reader scrolled up.
13. A planned or running run's page offers "Stop run". It asks once before it stops ("Stop run 12? What it has done so far is lost."). A planned run never starts; a running run is cancelled where it is and ends as soon as the executor and the factory notice, within the page's live updates (AC11). Either way the run ends "stopped", its summary names the person ("Stopped by anna while the run was going." or "Not started: anna stopped the run."), it has no cause category, the audit log records `run.stop` with the person, and its report counts as read (REQ-016 AC7), because the person who stopped it knows. A stopped run can be run again (REQ-003 AC11). A run that has already ended refuses the stop and says so. As JSON: `POST /api/runs/{id}/stop` (REQ-019).

### Business rules

- Cause categories: blocked with open questions → spec; timed out or over budget → context; the executor or the factory failed → infrastructure; the test command failed → prompt; tests pass but hidden scenarios fail → missing tests.
- Stop reason: the executor's own status (finished, failed, timed out, over budget, blocked); a run the patch guard rejected is "rejected by the patch guard", a stopped run "stopped". Planned and running runs have none.
- Files outside the plan: every path the patch adds, changes, deletes or renames (both paths of a rename) that is not one of the plan's task files (`impact-files.txt`, ADR-0048), compared exactly. They are counted for every patch the executor returns, so a patch the guard rejects shows them too. They are a signal for the reviewer, not a failed check.
- The test output kept is the last 16 KiB of the orchestrator's verification when it ran, else of the executor's own test command.
- The trajectory is stored per run as JSON lines beside the context bundles (`trajectories/run-<id>.jsonl` in the mode's data folder), readable by the factory's account only (QUAL-010); the run's page shows its last 200 lines (AC12).
- The token budget is the run type's as `factory/budgets.yaml` and `factory/run-types.yaml` set it when the page is read, not when the run ran; a run type without a token limit shows the tokens alone.

### Out of scope

- Undoing what a stopped run already wrote: a branch it pushed or a pull request it opened stays, as after a shutdown (REQ-004).
- Browsing runs by night; the night still limits how many runs start (REQ-003, REQ-004), but no page is organised by it.
- A/B comparisons, findings of report-level runs and suggested improvements: they are on the metrics page (REQ-035).

### Open questions

- None.
