# ADR-5qcp: The step writer repairs steps that do not build on today's code

- **Status:** Proposed
- **Date:** 2026-12-13
- **Requirements:** REQ-qj87, REQ-002

## Context

ADR-phw6 lets a step writer write the step definitions of a draft's hidden scenarios in one go. On
today's code those steps cannot build for new behaviour, and the check counts that as "fails today:
needs the code seam" only when every compiler error names a seam member. In a workshop on the
thermostat repository, refining a new feature ("Boost") in plain words, the Definition of Ready
regularly stayed at "The hidden scenarios run on today's code" not met:

- the repository treats warnings as errors, and the generated file had a warning;
- the seam was a new constructor or overload, and the compiler names the type, not a member
  (CS1729, CS7036);
- the generated file had a plain mistake: a wrong signature of existing code, a typo.

The people refining are not always developers. They cannot be asked to read compiler errors or to
name methods; the factory has to make its own steps build.

## Decision

- **Warnings off.** The factory puts `#pragma warning disable` at the top of every stored steps
  file, once.
- **The seam covers its types.** The seam's declaring types and constructors (`CodeSeam.Types`)
  count too, for a missing constructor or overload (CS1729, CS1501, CS1503, CS7036).
- **A repair loop.** When steps written by this check make no hidden scenario build on today's code
  for another reason, the check gives the step writer its previous file, its seam and the distinct
  compiler errors, as delimited data, and runs the scenarios again: at most twice
  (`RefinementService.MaxStepRepairs`). The last steps and outcomes are stored with the repair
  count, which the draft shows and the audit log records. Stored steps are not repaired again
  unless someone clicks **Write again**.
- The outcome of scenarios that did not build carries the compiler errors instead of the last
  lines of the build, so the draft and the repair read the same reason.

## Alternatives

- **Teach people to word the feature for the code.** The workshop would have to tell participants
  which methods to add; it does not work for their own repositories and not for non-developers.
- **Count any build failure as "needs the code seam".** A file that never builds would pass the
  Definition of Ready and then fail every run; the scenarios would check nothing.
- **Let the step writer run the build itself.** It is read-only by design (QUAL-004); the check
  already builds in a throwaway clone.

## Consequences

- New features reach "fails today: needs the code seam" without anyone reading code.
- A check can take up to three builds of the test project instead of one.
- Warnings in generated steps are never reported; the steps are test code the factory owns.
- A file that still does not build after two repairs blocks approval as before, now with the
  compiler errors in the draft.
