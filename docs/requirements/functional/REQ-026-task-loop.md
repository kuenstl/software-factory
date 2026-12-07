## REQ-026: Implementation in small tasks with a review per task

- **Status:** Implemented
- **Milestone:** 9
- **Rationale:** One agent session that implements a whole ticket drifts from the spec, and the only review comes after the pull request is open (REQ-007). The Superpowers skills (`obra/superpowers`, MIT; `writing-plans`, `subagent-driven-development`, `test-driven-development`) split the work into small tasks, give each task a fresh implementer and a fresh reviewer, and loop until the review is clean. The factory adopts that loop for unattended runs, driven by the orchestrator (ADR-0026).

### User story

As a team, I want a run type that plans small tasks, implements each one in a fresh agent session and reviews it before the next starts, so that spec deviations are caught and fixed during the night instead of in the morning review.

### Acceptance criteria

1. A run type with a `taskLoop` entry in `run-types.yaml` (`maxTasks`, `maxFixRounds`) runs as a task loop; a run type without it runs as before.
2. **Plan.** A fresh planner session gets the ticket, the spec, the impact files and `factory/task-loop/planner.md`, and returns the tasks in order, each with a number, a title, a brief and the files it touches. A plan with no task, with open questions, or with more tasks than `maxTasks` ends the run Blocked with an open question and no patch.
3. **Implement.** Each task runs on the run's executor in a fresh session, with a task bundle: the run's bundle plus `task-brief.md`, and a prompt rendered from `factory/task-loop/implementer.md`. The session works on a checkout that already holds every earlier task's accepted change, so its patch is the task's change only. A task session whose tests pass but that changes nothing (the earlier tasks already did it, or the session disputes a finding) succeeds with an empty patch, and the review follows as usual.
4. **Review.** After each implementation a fresh reviewer session gets only the task brief, the spec, the acceptance criteria, the task's diff, the earlier findings of this task, and `factory/task-loop/task-reviewer.md`; never the implementer's report or trajectory. It returns a spec verdict (compliant or not) and findings rated critical, important or minor, each with a file and, when known, a line.
5. **Fix loop.** A review that says "not spec compliant", or has a critical or important finding, starts a fix round: a fresh implementer session gets the brief and the open findings, and the reviewer then reviews the task's whole diff again with those findings. At most `maxFixRounds` rounds per task.
6. **At the cap.** When findings are still open after the last round, a critical finding or a spec verdict of "not compliant" ends the run Failed; important findings are parked: they become open questions of the run and the loop goes on. Minor findings never start a fix round; they are listed in the run's steps as deferred.
7. **Ledger.** The run's steps hold the loop's ledger, one line per plan, per implementation, per review and per task completion, e.g. `Task 1: fix round 1/2 (2 addressed, 0 open)` and `Task 1: complete (review clean)`. A finding counts as addressed when the re-review no longer reports it (same file and text); findings the re-review reports for the first time are counted as new. When the run's timeout stops the loop, the run ends TimedOut and keeps the ledger, the tokens and the patch of the tasks committed so far.
8. **Result.** The run's patch is all tasks' changes against the run's base commit; tests are those of the last implementation; token usage is the sum of all sessions per source, plus `planner` and `task-review`. The usual pipeline follows: patch guard, verification, pull request and the risk-based review (REQ-007), which is the loop's final whole-branch review.
9. An implementation that does not succeed (failed, blocked, timed out, over budget) ends the loop with that status. The run's budget covers the whole loop: every task session gets only what is left of the run's tokens and premium requests, and when the sum of all sessions reaches either limit, the run ends BudgetExceeded.
10. The task loop runs on executors that clone from the orchestrator's source mirror: `fake` and `copilot-sdk`. Planning a task loop run type on another executor is refused with "Run type <name> runs as a task loop, which executor <executor> does not support". A run planned before its run type became a task loop ends Failed with the same message when it starts.
11. In demo mode, `implement-in-tasks` on ACME-101 plans one task per spec rule; the reviewer finds that task 1 ends night mode at 05:00 and has no test for 05:59, the fix round corrects both, task 2 is clean, and the run's patch is the same as the one-shot run's.
12. A run that fails because a task did not pass its review is categorised "prompt" in the morning report (REQ-006).

### Business rules

- Rulings taken from Superpowers and adapted to an unattended run (ADR-0026): the reviewer never sees the implementer's report ("do not trust the report", taken to its end, as in REQ-007); fix rounds start a fresh session instead of resuming one, since a session cannot be resumed after its patch is collected; the loop never waits for a person, so the cap ends in a ruling (fail, park or defer), never in a question.
- The plan, the briefs and the findings come from model output that read untrusted ticket text; they reach every later prompt only as delimited data (QUAL-004).
- Every session in the loop is a fresh session with the run type's tool policy; planner and reviewer sessions get no tools at all. No session receives a token or pushes (QUAL-001).
- Defaults: `maxTasks` 8, `maxFixRounds` 2.

### Out of scope

- Running tasks in parallel (Superpowers never does either).
- The task loop on the TeamCity executor: its agent checks out from Bitbucket, where the loop's intermediate commits do not exist.
- A separate page for the ledger; it is part of the run report and the pull request description.

### Open questions

- None.
