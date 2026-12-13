# ADR-mj3n: The check against today's code runs in the background and starts on its own

- **Status:** Proposed
- **Date:** 2026-12-13
- **Requirements:** REQ-002

## Context

Since ADR-k99k a draft with hidden scenarios cannot be approved without a check against today's
code (ADR-0050). The check refreshes the mirror, lets the step writer write the step definitions
(ADR-phw6) and runs `dotnet test` on a clean checkout, so it takes minutes. The page waited on
one blocking request and showed only a disabled button saying "Running the hidden scenarios…":
no step, no elapsed time, no way to cancel, every other button of the draft disabled without a
reason, and leaving the page cancelled the request and with it the check. A design critique
(2026-12-13) named this the draft's biggest gap, and the product owner asked for the check to
start on its own, the alternative ADR-k99k left "worth considering later".

## Decision

- **Progress in memory, as for plan writing (ADR-0076).** The checks in progress, one per
  refinement, and why the last check of a refinement failed live in a singleton
  (`ScenarioCheckRuns`). A check is at *Waiting* (another check holds the machine; one check
  runs at a time), *Steps* ("Step 1 of 2: Writing the step definitions") or *Scenarios* ("Step 2
  of 2: Running the hidden scenarios on `<commit>`"). Every change announces `refinements`
  (REQ-030), and the refinement in every API answer carries the check in progress and the last
  failure.
- **The check outlives the page.** `POST /scenario-check` and `/steps/rewrite` run the check under
  the backend's stopping token, not the request's: only **Cancel**
  (`POST /scenario-check/cancel`), a newer draft or the backend stopping ends it early. A
  cancelled check stores nothing.
- **A second check of the same refinement is refused** while one runs; the page shows the running
  one instead of a button.
- **A change to the draft cancels the check it makes stale.** Sending the draft back, starting
  over and discarding cancel the check; a check whose hidden scenarios changed while it ran is
  cancelled by the automatic check (below) or refused at its end as before.
- **Automatic check.** A background service follows the change feed. Once `refinements` has
  been quiet for `Factory:Scenarios:AutoCheckQuietSeconds` (20 by default), it starts a check,
  as the actor `factory`, of every draft with hidden scenarios that has no current check, no
  check in progress and no automatic check of the same hidden scenarios before. So each version
  of the hidden scenarios is checked once on its own; a failed or cancelled check is not repeated
  until the scenarios change or someone presses **Check again**. A running check of older
  scenarios is cancelled first.
- `Factory:Scenarios:AutoCheck` turns it on or off. Unset, it is on in real mode and off in demo
  mode, where the tests and the walkthrough need the button to stay the step they press.
- **The button stays** as **Check again** after a check (the base branch moved on, or a check
  failed), and as **Check against today's code** where the automatic check is off.

## Alternatives

- **A queue with a database table.** A check that outlives a restart would need it, but a restart
  ends `dotnet test` anyway; the draft simply needs a new check, which the automatic check starts.
- **Start a check on every save.** Each toggle of a Hidden box would start a build; the quiet
  period and "once per version of the hidden scenarios" bound that.
- **Return 202 and let the page poll.** The page already follows the change feed; keeping the
  request open until the result changes no client and no test.

## Consequences

- The approval bar shows the check's step, its elapsed time and Cancel; Save draft and Send back
  stay usable while it runs.
- Each new version of the hidden scenarios costs one step-writer session and one test run in real
  mode, without anyone asking for it. Teams that do not want that set `AutoCheck` to `false`.
- This supersedes "The check runs only when someone presses **Check against today's code**" in
  ADR-0050.
