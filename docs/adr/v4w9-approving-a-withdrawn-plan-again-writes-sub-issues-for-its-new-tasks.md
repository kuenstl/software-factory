# ADR-v4w9: Approving a withdrawn plan again writes sub-issues for its new tasks

- **Status:** Accepted
- **Date:** 2026-12-16
- **Requirements:** REQ-034
- **Supersedes:** "approving again writes none twice and none new" of ADR-ky3x

## Context

ADR-ky3x keeps the sub-issues a plan's approval wrote when the approval is withdrawn, and approving
again wrote none. But a withdrawn plan can be edited and written again: its tasks are replaced while
the plan keeps the old list with its keys, so the second approval wrote nothing and the tracker's
sub-issues described tasks the plan no longer has, without anyone being told.

## Decision

- Approving a plan whose earlier approval wrote all its sub-issues builds the list again from the
  current tasks (REQ-034 AC16) and **matches each to an earlier sub-issue by its title** (trimmed,
  case ignored; each earlier one matches once). A match keeps its key and is not written again; a
  task without one gets a **new** sub-issue, written as on the first approval.
- An earlier sub-issue that matches no task stays on the plan, marked **no longer in the plan**. The
  plan page lists it with its key, and the audit entry of the approval names it. The factory does
  not close, change or delete it in the tracker (REQ-034, out of scope): the person does that in
  the tracker.
- Plans have no stable task id; the title is what the sub-issue shows in the tracker, so it is the
  match. A task whose title changed counts as new.
- An approval that stopped half-way is still finished as it was fixed (AC16), without matching again.

## Alternatives

- **Write none on re-approval (ADR-ky3x).** Silent drift between the plan and the tracker.
- **Close or rewrite the sub-issues that no longer match.** A tracker write on a person's second
  thought; still out of scope.
- **A stable task id kept across edits and rewrites.** The agent writes a new plan from scratch, so
  an id would be matched by title anyway.

## Consequences

- A rewritten plan's tracker shows its new tasks, and the person sees which old sub-issues to close.
- A task renamed by a small edit gets a second sub-issue; the old one is listed as no longer in the plan.
