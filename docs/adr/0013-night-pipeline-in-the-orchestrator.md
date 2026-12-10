# ADR-0013: The night runs in the orchestrator: in-process scheduler, guard before verification, verification on a clean clone

- **Status:** Accepted; the morning report superseded by ADR-0043
- **Date:** 2026-11-21
- **Requirements:** REQ-003, REQ-004, REQ-005, REQ-006, REQ-012, REQ-013, QUAL-001, QUAL-002, QUAL-006

## Context

Milestone 6 turns approved specs into runs, runs them at night within the
budgets, and leaves a morning report. Each run must be checked before
anything is pushed, verified against hidden scenarios the agent never saw,
and published only through the audited write path. It has to run in demo
mode with the FakeExecutor and in tests without waiting for real nights.

## Decision

- **Pure rules in Core:** `RunPlanner`, `NightClock`, `PatchGuard`
  (with `UnifiedDiff`), `FailureCategories` and `MorningReport` are pure and
  unit-tested. A night is named by the date its window starts.
- **One pipeline in the orchestrator:** `NightRunner` (Factory.Web) takes a
  run through bundle, executor, patch guard, verification, failure category
  and publishing. Publishing (branch, pull request, Jira comment, review
  request) goes through `OutboundWriter` with the actor `factory`.
- **In-process scheduler:** `NightScheduler` is a `BackgroundService` with a
  30-second `PeriodicTimer` that calls `NightRunner.TickAsync`. A tick starts
  at most `maxParallelRuns` due runs and waits for them. Tests turn the
  scheduler off (`Factory:SchedulerEnabled=false`), set a `TimeProvider` and
  tick by hand. No Hangfire or Quartz: one process, one timer.
- **Guard before verification:** a rejected patch is never built or run, and
  nothing is pushed.
- **Verification on a clean clone:** `GitVerifier` clones the source mirror at
  the run's base commit, applies the patch with `git apply`, runs the run
  type's test command and then the hidden scenarios. The demo scenario runner
  (`StepBindingScenarioRunner`) turns each hidden scenario into a generated
  xUnit test through step bindings for the thermostat. Other repositories
  need their own bindings; a step without one fails its scenario.
- **Source mirror port:** `ISourceMirror` hands out the local repository and
  its head commit. Demo mode copies `samples/demo-repo` into a git repository
  in the data folder; the production mirror is RISK-005.

## Consequences

- The FakeExecutor's per-version patches (`ACME-101.v1.diff`,
  `ACME-102.v2.diff`) make the demo night show a "missing tests" run, a
  rejected patch and an A/B winner without a model.
- Verification runs the agent's code on the orchestrator machine (RISK-004).
- A tick that takes long (a real agent run) delays the next tick; runs of
  one tick do not overlap with the next.
- Mutation testing stays a no-op extension point (`IMutationTester`).
