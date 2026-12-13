# ADR-xwk5: A review fix leaves the factory's acceptance files alone and may change the pull request's own tests

- **Status:** Proposed
- **Date:** 2026-12-13
- **Requirements:** REQ-nj7d, REQ-qj87, REQ-012

## Context

A review fix of THERMOSTATDEMO-49's pull request was rejected with nine patch guard findings. The agent had changed
the feature files the pull request's second commit carries (`Features/THERMOSTATDEMO-49/`, visible and hidden) and the
stored step definitions (`Steps/Generated/Refinement10Steps.cs`), and it had removed two assertion lines from
`Steps/BoostSteps.cs`, a step file it wrote itself in the same pull request.

The acceptance files grade the fix run as they graded the first run (ADR-phw6), so the guard is right to reject a change
to them: the agent would grade itself. But nothing told the fix agent so. The fix prompt does not name them, the pull
request's diff shows them as part of "the change so far", and a reviewer's finding on one of them went to the agent like
any other. The whole run was lost.

Removing assertions is rejected so that an agent cannot weaken the tests that guard the code. A test the same pull request
added never guarded the base branch, and a reviewer may rightly ask to drop a wrong or redundant check in it.

## Decision

- **Findings on the factory's acceptance files stay with people.** A finding on a path the patch guard protects as
  grading the run (REQ-qj87 AC9) is not left to fix. The review board counts it separately and says a person changes
  those files on the branch. When every accepted finding is about them, the fix is refused.
- **The fix agent is told.** The prompt placeholder `{{acceptanceFiles}}` lists those paths. The `fix-review` v2 prompt
  says not to change them, and to keep the code seam's signatures when a finding asks for a rename, writing the conflict
  into the run report instead. The guard's rejection stays as the last line.
- **The pull request's own tests may change in a review fix.** Removing assertion lines from a test file that the pull
  request's diff adds is a flag, not a rejection. The hidden scenarios and every other test still grade the fix, and the
  reviewer sees the flag. A test file the base branch has keeps the rejection.
- **The hidden examples are readable to a fix agent.** The pull request carries them after the first run (ADR-phw6), so
  the fix checkout and its diff hold them while they grade the fix. This is accepted: the fix agent works on accepted
  findings, not on new behaviour, and the guard keeps it from changing them.

## Alternatives

- **Let the fix agent change the acceptance files and grade the fix without them.** A reviewer's finding on a scenario
  would be fixed in one run, but the fix would be graded only by tests the agent can change.
- **Hand findings on acceptance files to the step writer.** It works on drafts before approval; after approval the
  pull request is the place to change them, and a person decides what the acceptance should be.
- **Keep rejecting assertion removals in every test file.** A reviewer who asks to remove a wrong assertion could never
  get it from a review fix.
- **Remove the hidden feature files from the fix checkout.** The pull request's branch is the fix's base, and the files
  are already in its review; hiding them in one checkout gains little.

## Consequences

- A review fix no longer fails on files it was never told about, and a reviewer sees which of their findings remain
  theirs.
- A review fix can weaken a test the pull request added; the flag shows it to the reviewer.
- A configuration with its own fix prompt gets `{{acceptanceFiles}}` only when its prompt uses it; the guard and the
  board's split apply either way.
