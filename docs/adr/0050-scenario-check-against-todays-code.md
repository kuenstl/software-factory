# ADR-0050: The check against today's code is a button; it blocks only a draft that would change nothing

- **Status:** Accepted; "an unbound scenario blocks nothing" superseded by ADR-0081, "not running the check blocks nothing" by ADR-k99k, "the check runs only when someone presses the button" by ADR-mj3n
- **Date:** 2026-12-11
- **Requirements:** REQ-002, REQ-027, REQ-022

## Context

The workshop's ready gate says the hidden scenarios must run red on today's code before a spec
is approved: a scenario that already passes cannot show that the work did anything. The factory
already runs hidden scenarios on a clean checkout (REQ-013) and on the base commit for bug fixes
(REQ-027). It does that with a real `dotnet test`, which takes minutes.

Three things stand in the way of a strict rule:

- Some rules guard behaviour that must not break. ACME-101's "the set target applies by day"
  passes today, correctly.
- Hidden scenarios cannot be edited in the draft.
- A refactoring is the opposite case: there every scenario must pass before and after.
  A refinement does not know the run type, which is chosen later in the run planner.

## Decision

- The check runs only when someone presses **Check against today's code** on a draft. It
  refreshes the mirror, runs the draft's hidden scenarios on a clean checkout of the mirror's
  head, and stores each outcome on the refinement: passes, fails, or unbound (the step has no
  binding, or nothing built). The stored check also records the commit and a hash of the
  scenarios, so a check of older scenarios no longer counts.
- The draft gets a checkbox: **Behaviour must not change (refactoring)**.
- The Definition of Ready gets one more check, which only a current, stored check can fail:
  - Without the box: "A hidden scenario fails on today's code". It fails only when every
    scenario passes, because then the ticket would change nothing. Scenarios that pass are
    listed as already true today; they guard existing behaviour.
  - With the box: "Every hidden scenario passes on today's code". It fails when a scenario that
    ran fails, because then the scenario does not describe today's behaviour.
- Not running the check blocks nothing.

## Alternatives

- **Run the check on every approval.** Every approval, demo mode and tests included, would
  take minutes. The team decided on a button (2026-12-11).
- **Block on any passing scenario.** Rules that guard existing behaviour would have to go,
  and the demo ticket ACME-101 could not be approved after a check.
- **Only show the result.** Then a spec that changes nothing could still be approved.

## Consequences

- One field more on the draft (`Refactoring`), and a stored check per refinement.
- The check runs scenario code on the orchestrator's machine, as verification does (RISK-004).
- The run planner does not yet read `Refactoring` to choose the `refactor` run type. That can
  follow.
