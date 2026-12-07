# ADR-0026: Small tasks with a review per task, driven by the orchestrator (Superpowers task loop)

- **Status:** Accepted
- **Date:** 2026-11-23
- **Requirements:** REQ-026, REQ-007, REQ-014, QUAL-001, QUAL-004; AGENTS.md rules 4–6

## Context

A run hands the whole ticket to one agent session. When that session drifts from
the spec (the demo's v1 prompt ends night mode at 05:00 instead of 06:00), nobody
notices before the risk-based review in the morning (REQ-007). The Superpowers
skills (https://github.com/obra/superpowers, MIT, commit `22f0b46`) solve this for
interactive agents: `writing-plans` splits a spec into small tasks, and
`subagent-driven-development` runs a fresh implementer per task, a fresh task
reviewer (spec compliance, then code quality) after each, a fix loop with a round
cap, and one broad review at the end.

Those skills assume an interactive controller agent that dispatches subagents,
resumes them and writes a ledger file. The factory's sessions are unattended,
sandboxed and audited, and run on executors (fake, Copilot SDK, TeamCity) that
know nothing of subagents.

## Decision

- **The orchestrator is the controller.** `TaskLoopRunner` (Factory.Executors)
  plans, starts every session, reviews, counts fix rounds and keeps the ledger.
  No agent dispatches another agent, so the loop works on any agent runtime,
  is deterministic in demo mode, and every step is in the run's report.
- **Opt in per run type.** `taskLoop: { maxTasks, maxFixRounds }` in
  `run-types.yaml`; `implement-in-tasks` is the first such run type.
  `implement-ticket` is unchanged.
- **Sessions are fresh and narrow.** Planner and task reviewer are sessions with
  no tools (like the hunk reviewer of ADR-0014). Each task runs on the run's
  executor with a task bundle: the run's bundle plus `task-brief.md` and a prompt
  from `factory/task-loop/implementer.md`. The instructions in `factory/task-loop/`
  are adapted from the Superpowers prompts and credit them.
- **A local loop repository carries the tasks.** The runner clones the source
  mirror, commits every accepted task patch, and points the next session's
  `WorkspaceInfo` at that repository and its head. Executors need no change, and
  each session's patch is its own task only. The run's patch is the loop's diff
  against the base commit; the night pipeline then guards, verifies and publishes
  it as before. Nothing in the loop pushes or holds a token.
- **Rulings for an unattended run** (where Superpowers would ask a person):
  - The task reviewer never gets the implementer's report or trajectory.
    Superpowers says "do not trust the report"; the factory, as in REQ-007,
    does not hand it over at all.
  - Fix rounds start a fresh session with the open findings instead of resuming
    the implementer: a session ends when its patch is collected.
  - The re-review sees the task's whole diff and the findings it must verdict.
  - At the cap, an open critical finding or a "not compliant" verdict fails the
    run; open important findings are parked as open questions and the loop goes
    on; minor findings are deferred in the ledger and never start a round.
  - A plan with questions, no task, or more than `maxTasks` tasks blocks the run.
- **The final whole-branch review is the existing one.** Guard, verification with
  hidden scenarios and the risk-based review of the pull request (REQ-007) take
  that role; the loop adds no second final review.
- **Budget and timeout cover the whole loop.** All sessions' tokens count against
  the run's `maxTokens`; the run's timeout cancels the loop as a whole.

## Alternatives

- **Copy the Superpowers skills into the bundle and let one agent run the loop.**
  Smallest change, but it depends on subagent and skill support in the Copilot
  CLI that is not verified (AGENTS.md rule 2), the per-task reviews would be
  invisible to the audit, and the demo could not show them.
- **Resume the implementer for fix rounds.** Closer to Superpowers, but the
  executors collect the patch and end the session; keeping sessions alive would
  change every executor.
- **Run tasks in parallel.** Superpowers forbids it (conflicts); so do we.

## Consequences

- A loop run costs more: one planner session, one or more implementer and
  reviewer sessions per task. `implement-in-tasks` has a larger budget
  (60 premium requests, 90 minutes).
- The TeamCity executor cannot run the loop: its agent checks out from Bitbucket,
  where the loop's commits do not exist. Planning refuses that combination.
- The Copilot planner and task reviewer are UNVERIFIED without a Copilot login,
  like the hunk reviewer; they parse untrusted JSON field by field, and an
  unreadable review never passes a task.
