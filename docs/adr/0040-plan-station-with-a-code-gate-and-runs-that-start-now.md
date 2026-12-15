# ADR-0040: Station 2 writes a reviewed plan behind a code gate, and runs start now

- **Status:** Accepted; the impact files from refinement superseded by ADR-0048; starting runs by hand superseded by ADR-0051; the rejected alternative of tasks as sub-tasks taken up by ADR-d6mj; the fixed read-only tool policy of the planning agent made configurable by ADR-zw5m
- **Date:** 2026-12-09
- **Requirements:** REQ-034, REQ-003, REQ-004, REQ-011, REQ-016, QUAL-002, QUAL-004

## Context

Station 2 of the workshop ("Plan review: five checks before a plan is approved") plans *how*
a ticket is implemented, not *when*. Until now the "Plan" stage only scheduled runs (run type,
prompt versions, executor, tonight or now), and an approved spec went straight to the executor.
The pieces of a plan (impact files, one sub-task per rule) were approved together with the
spec, so nothing checked the tasks. Scheduling for the night window turned out not to be
needed: a run can start as soon as it is started.

## Decision

- **A plan is its own record** (`ImplementationPlan`), tied to one approved refinement:
  research findings, tasks (title, files, rules, check, size S/M/L) and the texts risk,
  rollback, out of scope and open questions. State Drafted, then Approved.
- **Research, plan, split as separate agent sessions** (`IPlanningAgent`), each with its own
  prompt under `factory/planning/` (`research.md`, `plan.md`, `split.md`). The agent gets the
  approved spec, its rule names and the impact files as delimited data, never the hidden
  scenarios (QUAL-002, QUAL-004). Demo mode has a deterministic agent; real mode uses a Copilot
  session with a read-only tool policy, like the refinement agent.
- **The five checks are code** (`PlanReview`), the same input giving the same result, as at the
  Definition of Ready. Scenario coverage is checked through rules: hidden scenarios are one
  file per rule, so the checks never need their text. "Fits one context window and one
  commit" is the size: an `L` task must be split. Risk per task comes from `risk-zones.yaml`.
- **Approval is a person's**, and only when all five checks pass.
- **Runs need an approved plan** (report runs excepted), and the plan is `plan.md` in the bundle.
- **No schedule.** Every run starts at the next tick with a free slot. The night window stays
  as the unit of the morning report and of `maxRunsPerNight`; `Run.NotBefore` is no longer set.

## Alternatives

- An agent that reviews the plan against the five checks: not reproducible, and the workshop's
  gate is "code checks first, then a human decides".
- Tasks as Jira sub-tasks: Jira already gets one sub-task per rule (REQ-002); a second set
  would need a write path and a sync for every edit. Out of scope for now.
- Keeping "tonight" next to "start now": more states, a refusal for nights that are over, and
  a schedule the team no longer uses.
- One run per task: a better fit for "one task, one commit", but it changes verification,
  the patch guard and the morning report. A run works from the whole plan.

## Consequences

- The Plan stage now has a work step (writing and reviewing the plan) before the waiting.
- Existing acceptance scenarios approve a plan after the spec. The scenario "runs for tonight
  wait for the night window" is replaced by "a run starts outside the night window".
- `budgets.yaml` keeps `night.start` and `night.end`; they no longer hold runs back.
