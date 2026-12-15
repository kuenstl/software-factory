# ADR-xj9m: Hidden scenarios can be turned off

- **Status:** Proposed
- **Date:** 2026-12-13
- **Requirements:** REQ-038, REQ-qj87

## Context

Hidden scenarios grade a run with examples the agent never sees (REQ-038). To run them the factory
checks every draft against today's code, writes the Reqnroll step definitions they still need
(REQ-qj87, ADR-phw6) and commits feature files and step code into the pull request. In practice
that chain fails often (unbound steps, seams in test code, builds that break), and each failure
blocks approval or fails a run for reasons that have nothing to do with the change. For a
workshop the team wants none of it: no hidden scenarios and no new source code the factory
writes itself.

## Decision

- **One machine setting, `Factory:Scenarios:Hidden`, `false` by default.** It sits next to
  `AutoCheck` in the `Factory:Scenarios` section, so it can be flipped in `appsettings.json` or
  with `Factory__Scenarios__Hidden=true` without a commit to `factory/`. Off by default (decided
  2026-12-15): the chain fails too often to be what a new factory starts with; a team turns it on
  once its repository has Reqnroll set up (`docs/reqnroll-scenarios.md`).
- **Off means off, at the source.** `RefinementDraft` puts every example in the visible feature
  file, so a draft has no hidden scenario; hiding one is refused. Everything that hangs on hidden
  scenarios (the check against today's code, the step writer, the automatic check, the ready
  checks of ADR-k99k) has nothing to do; the check is refused outright and the automatic one
  stays idle. A draft built while they were on shows its hidden examples when it is approved.
- **Runs use nothing of the refinement for grading.** The night runner gives the verifier an
  empty suite, guards and restores no step folders, and publishes no second commit: the pull
  request carries only the agent's patch. The agent still gets the visible feature files in its
  bundle (REQ-038 AC7).
- **Fail-to-pass and pass-to-pass fall back to the tests.** Both need hidden scenarios on the base
  commit; with them off such a run type is verified like any other, and its summary says that
  the tests alone graded it, rather than failing every bug fix with "the bug is not reproduced".

## Alternatives

- **A setting in `factory/` (team configuration).** Versioned with every run, but it needs a
  commit to change and it is a property of the machine's setup (Reqnroll, step writer) more than
  of the team's process.
- **Keep the visible feature files in the pull request.** Without step definitions Reqnroll
  reports their steps as undefined, which can fail the product's build; the workshop wanted no
  generated files at all.
- **Only switch off the step writer.** Hidden scenarios would then check nothing in a repository
  without bindings and block approval (REQ-qj87 AC11).

## Consequences

- A factory without the setting, demo mode included, runs without hidden scenarios; the test suite
  and the end-to-end tests turn them on explicitly, since most of them exercise them.
- Runs are graded by the test command only, so a run can succeed without any check that it meets
  the examples; the review board and the visible scenarios the agent turns into tests carry that.
- Run results show no hidden scenario counts while the setting is off.
- Turning it back on affects new drafts; approved refinements keep the visible files they had.
