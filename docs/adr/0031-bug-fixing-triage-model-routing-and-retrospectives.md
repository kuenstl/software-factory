# ADR-0031: Bug-fix runs with fail-to-pass verification, triage, a model per run type and factory retrospectives

- **Status:** Accepted; the morning report superseded by ADR-0043
- **Date:** 2026-12-08
- **Requirements:** REQ-010, REQ-013, REQ-014, REQ-027, REQ-028, REQ-029, QUAL-002, QUAL-004

## Context

We compared the factory with Warp's agent factories, which define a factory as code (a
`factory.yaml` with workers for triage, spec, implementation, review and verification, stages
with human gates, model routing, a skill that reproduces a bug report before it is fixed, and
agents that propose changes to the factory's own configuration;
[factory as code](https://docs.warp.dev/factories/factory-as-code/),
[blueprints](https://docs.warp.dev/factories/blueprints/),
[bug investigation](https://www.warp.dev/use-cases/bug-investigation)).

Most of it we already have under other names: `factory/` is the factory as code (REQ-010), the
refinement is the spec stage (REQ-002), autonomy levels are the gates (REQ-024), the risk-based
AI review runs before a person reviews (REQ-007), and hidden scenarios verify what the agent
cannot see (REQ-013). Four things were missing:

- No run type for bugs. `implement-ticket` can fix a bug, but nothing checks that the bug was
  there before the patch: a patch that adds a passing test and changes nothing would look the same.
- No triage of tickets before refinement.
- One model per executor for every kind of run, though a report-only run needs less.
- No way to learn from the factory's own runs, other than a person reading the morning reports.

## Decision

1. **Bug-fix runs (REQ-027).** A `fix-bug` run type with a prompt and a `reproduce-bug` skill:
   test first, then the fix. A new run type field `verifyFailToPass` makes the orchestrator's
   verification run the hidden scenarios on the unpatched base commit first. At least one must
   fail there (else the run fails as `spec`: the bug is not reproduced), and each of those must
   pass with the patch (else it fails as `prompt`: the bug is not fixed). The check uses the
   hidden scenarios, not the agent's tests, because the agent cannot see or change them (QUAL-002).
2. **Triage runs (REQ-028).** A `triage` run type at autonomy `report`. Its findings are open
   questions in the run report and show in the morning report, like the tech-debt scan (REQ-025).
   It needs no new code: report-level runs already exist (REQ-024).
3. **A model per run type (REQ-010 AC9, REQ-014 AC15).** An optional `model` on a run type,
   carried in `run.json`. It wins over the executor's configured model, which stays the default.
4. **Factory retrospectives (REQ-029).** A `factory-retrospective` run type at autonomy `report`
   with a new placeholder `{{runHistory}}`: the last 30 finished runs, one line each, delimited as
   untrusted data because open questions and findings come from agents and tickets (QUAL-004).
   The agent proposes changes; it cannot make them, because `factory/` is a protected path.

## Alternatives

- **One `factory.yaml` with stages and gates.** Our three files and the fixed pipeline of
  `NightRunner` are easier to read for workshop participants (QUAL-009); autonomy levels already
  say how far a run goes. Not taken.
- **Start runs from an issue label or a mention**, as Warp's integrations do. It bypasses the
  approved refinement and the night window (REQ-003, REQ-004). Not taken.
- **Run the agent's new tests on the base commit** instead of the hidden scenarios. That needs the
  test part of the patch split from the fix, and the agent controls those tests. Not taken.
- **Let the retrospective change `factory/` on a branch.** A change to the factory changes
  every later run; a person decides. Not taken.

## Consequences

- A bug fix that passes is proven against the bug as the refinement described it. A bug whose
  hidden scenarios pass on the base commit cannot be shipped as a fix: the refinement must
  describe the bug's behaviour.
- Fail-to-pass verification runs the hidden scenarios twice, which makes the night longer for
  `fix-bug` runs.
- `RunResult` has a new column `ScenariosReproducing` (migration `FailToPassVerification`).
- Each repository's step bindings must cover the steps of its bug scenarios; the demo bindings
  now cover the usage statistics.
- The run history in a retrospective's prompt grows with the number of runs, up to 30 lines.
