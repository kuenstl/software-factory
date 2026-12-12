# ADR-0081: A hidden scenario with an unbound step blocks approval once checked

- **Status:** Proposed; "not running the check still blocks nothing" superseded by ADR-k99k; a draft with an unbound step waits for a person only for steps the factory could not write (ADR-phw6)
- **Date:** 2026-12-12
- **Requirements:** REQ-002, REQ-013

## Context

ADR-0050 added the **Check against today's code** button. It stores each hidden scenario as
passes, fails or unbound, and the Definition of Ready only asks whether some scenario fails
(or, for a refactoring, whether every scenario that ran passes). An unbound scenario blocks
nothing.

But a hidden scenario whose step has no binding can never check anything: verification after
the run compiles the same steps with the same bindings, and an unbound step fails its scenario
(REQ-013 AC5). Approving such a draft schedules a run that fails verification however good the
agent's change is. The check already knows this before approval; it only does not say so in
the Definition of Ready.

"Unbound" in ADR-0050 also covers hidden scenarios that did not build or gave no result. That
case is different: a binding may call code the ticket is about to add (a new method), so the
scenarios do not build today but will after the change. Blocking it would block exactly the
tickets that add behaviour.

## Decision

- A scenario outcome records on its own whether a step has no binding (`Unbound`), decided
  from the step texts and the bindings, whether the scenarios built or not.
- While a check of the current hidden scenarios is stored, the Definition of Ready also asks
  **"Every hidden scenario step has a binding"**, with or without the refactoring box. It is
  not met when a checked scenario has an unbound step.
- A scenario that did not build or gave no result, with every step bound, blocks nothing. The
  draft shows it as "checks nothing yet: did not run on today's code", no longer as unbound.
- Not running the check still blocks nothing (ADR-0050 stays as it is there).
- This supersedes in ADR-0050 that an unbound scenario never blocks approval.

## Alternatives

- **Block any scenario that did not run.** Blocks every ticket whose bindings call code the
  ticket adds.
- **Check the bindings at approval without the button.** The bindings live with the scenario
  runner in Executors; Core's ready check cannot see them, and the check is where the runner
  is already called.
- **Leave it as a warning.** The team asked for the gap to be closed (2026-12-12): a draft that
  is certain to fail verification should not be approved.

## Consequences

- One more field on a stored scenario outcome (`Unbound`, JSON in the refinement row; a check
  stored before has `false` and blocks nothing until it is run again).
- Steps the draft's rules need must be bound (or reworded to bound phrases) before approval,
  once someone has run the check. For a customer repository this means writing its bindings
  first (REQ-013).
- The draft tells "no binding" and "did not build" apart.
