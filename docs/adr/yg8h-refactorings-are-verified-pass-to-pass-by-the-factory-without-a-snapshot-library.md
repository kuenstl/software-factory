# ADR-yg8h: Refactorings are verified pass-to-pass by the factory, without a snapshot library

- **Status:** Accepted
- **Date:** 2026-12-12
- **Requirements:** REQ-022, REQ-027, REQ-013

## Context

The refactor prompt (REQ-022) tells the agent to write characterisation tests, run them on the
unchanged code, and only then restructure the code. Nothing checked that it did. If the agent
writes its tests against the restructured code, they pin the new behaviour, not the old one,
and prove nothing.

A snapshot ("approval") testing library such as Verify was considered for the characterisation
tests. Verify's packages now ship under the Open Source Maintenance Fee EULA, which requires a
paid licence for commercial use. A library also does not solve the trust problem: the snapshot
is recorded by the agent, in the agent's checkout. Comparing a value before and after needs no
library either: a plain assert, or `System.Text.Json` output compared with a string, does it.

For bug fixes the factory already runs checks on the base commit itself (fail-to-pass, REQ-027,
ADR-0031).

## Decision

- A run type field `verifyPassToPass` (refactor sets it). Setting it together with
  `verifyFailToPass` is a configuration problem, and so is setting it at autonomy `report`.
- With it, `GitVerifier` runs two extra steps on the clean checkout of the base commit before
  the patch is applied:
  1. the hidden scenarios, as for fail-to-pass;
  2. the test command, with only the patch's test files applied (`git apply --include` for each
     path `PatchGuard.IsTestFile` accepts). This skips the code change, so the agent's new
     tests run against the old code.
  The checkout is cleaned, then the whole patch is applied and verified as usual.
- `NightRunner.PassToPassProblem` decides, in this order:
  - a hidden scenario that does not pass on the base commit fails the run as `spec`: it does
    not describe today's behaviour;
  - tests that fail on the base commit fail the run as `prompt`: the characterisation tests do
    not pin today's behaviour;
  - a hidden scenario that passed on the base commit and does not pass with the patch fails the
    run as `prompt`: the behaviour changed.
- The pull request description reports the check. The counts are stored on the run result
  (`ScenariosKept`, `BaseTestsPassed`).
- No snapshot library. The skill `skills/characterisation-tests.md` tells the agent how to pin
  values with plain xUnit asserts, and how to pin wide objects as JSON with `System.Text.Json`.

## Alternatives

- **Verify (or ApprovalTests).** Costs a licence, adds a dependency to every product
  repository, and still trusts snapshots the agent recorded itself.
- **Only the hidden scenarios before and after.** Cheaper, but the agent's characterisation
  tests, which cover far more of the code than the person's scenarios, would stay unchecked.
- **Run every test on the base commit, not only the patch's test files.** The tests of the
  restructured code may not build without it; the patch's test files are what the
  characterisation step produced.

## Consequences

- A refactoring costs one more test run and one more scenario run on the orchestrator.
- Tests the agent adds for new classes do not build on the base commit and fail the run. The
  refactor prompt says so: new tests must use the code as it is before the change.
- A test file whose hunks depend on a non-test file changed in the same patch (a new test
  helper outside `tests/`, for example) fails the check. That is rare and shows up as a
  `prompt` failure with the test output.
