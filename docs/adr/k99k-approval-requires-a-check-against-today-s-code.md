# ADR-k99k: Approval requires a check against today's code

- **Status:** Proposed
- **Date:** 2026-12-12
- **Requirements:** REQ-002, REQ-013

## Context

ADR-0050 added **Check against today's code** and ADR-0081 made an unbound step block approval,
but only once someone had run the check: "Not running the check still blocks nothing." So a
draft whose hidden scenarios use phrases the repository has no step definitions for could be
approved without anyone seeing it. A real run of THERMOSTATDEMO-22 showed the cost: the agent
worked for a run, the run ended "Succeeded · missing tests" with 0 of 5 hidden scenarios, every
one "No binding for the step", and the result said nothing about the change. The check would
have shown the unbound steps before approval.

## Decision

- The Definition of Ready of a draft with hidden scenarios asks **"The hidden scenarios are
  checked against today's code"**. It is met only while a check of the draft's current hidden
  scenarios is stored (`ScenarioChecks.Current`). A draft that changed its hidden scenarios after
  the check (an example hidden or shown, a rule changed, sent back) needs a new check.
- The checks a stored check adds (ADR-0050, ADR-0081) stay as they are.
- A draft without hidden scenarios asks nothing more: there is nothing to check.
- This supersedes "Not running the check still blocks nothing" in ADR-0081 and the same in
  ADR-0050.

## Alternatives

- **Run the check on approval.** Approval would build and test the product repository and take
  seconds to minutes, and a refusal would come from a button that promises to write to Jira.
  The check is its own action with its own result in the draft.
- **Run the check automatically when the draft is ready.** Each change to an example would start
  a build; worth considering later, and it would still need this ready check.
- **Leave it optional.** That is the gap this closes.

## Consequences

- Every approval of a draft with hidden scenarios takes one more click and one build of the
  product's test project. In demo mode that is the demo repository (a few seconds).
- Tests that approve demo drafts check first; outside the tests about the check itself, the test
  app stands in a check where every hidden scenario fails (`FailingScenarioBaseline`), so they do
  not build the demo repository.
