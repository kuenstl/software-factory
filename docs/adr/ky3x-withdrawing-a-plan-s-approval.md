# ADR-ky3x: Withdrawing a plan's approval

- **Status:** Accepted
- **Date:** 2026-12-15
- **Requirements:** REQ-034, REQ-003

## Context

An approved plan was final (REQ-034 AC8): "it is not changed again". Approval starts the plan's
run, which usually waits for the night window. A person who notices only after approval that the
plan leaves a question open ("does 06:00 still count as night?") had no way back: open questions
are answered on a draft (ADR-p7zj), and the only other route was refining the ticket again, which
throws away the spec's approval, its hidden scenarios and the plan for what is often an
implementation detail.

## Decision

- **"Withdraw approval"** on an approved plan (`POST /api/plans/{id}/unapprove`, audit
  `plan.unapprove`) turns it back into a draft: who approved it and when are cleared, and the
  page offers editing, adding and answering open questions, writing again and "Approve and
  start" as for any draft. Decisions, run type and research stay.
- **Only while no run of the plan is executing.** A run of the plan that is still waiting to start
  (`Planned`) is cancelled with the reason, and its report is marked read by the person who
  withdrew, so it does not wait on the overview. A running run refuses the withdrawal: the person
  waits for it to end. Ended runs stay as they are; approving again starts a new run.
- **Sub-issues already written stay.** The tracker is not touched (updating or closing sub-issues
  stays out of scope). The plan keeps its list, so approving again writes none twice and none
  new. Only an approval that stopped half-way (some sub-issues written, some not) still blocks
  editing until it is finished.

## Alternatives

- **Refine the ticket again.** Already possible, but it costs the spec's approval and a new plan
  for a question that belongs to the plan.
- **Answer open questions on an approved plan.** Changes a plan a run may be working from without
  the five checks and a person's approval around it.
- **Close or rewrite the written sub-issues.** Writes to the tracker on a person's second thought;
  a team that wants that does it in the tracker.

## Consequences

- An approved plan is no longer final until its run starts; `plan.md` is still built only from an
  approved plan, so a run never works from a draft.
- After a withdrawal, the tasks may drift from the sub-issues written earlier. The page says so
  before the person withdraws.
