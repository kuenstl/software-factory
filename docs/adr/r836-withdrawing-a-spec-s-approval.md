# ADR-r836: Withdrawing a spec's approval

- **Status:** Accepted
- **Date:** 2026-12-15
- **Requirements:** REQ-002, REQ-034, REQ-037

## Context

An approved refinement was read-only (REQ-002 AC12). A developer who noticed after approval that the
spec missed a rule, or wanted to talk a rule over with the agent again, could only refine the ticket
afresh: a new refinement from the first step, which throws away the conversation, the decisions, the
hidden scenarios and their check. Send back (ADR-0049), which keeps the idea, the why and the decisions
and returns to the rules, was refused because the approval had already written the spec comment to the
tracker. ADR-ky3x made the same move for a plan.

## Decision

- **"Withdraw approval"** on an approved spec (`POST /api/refinements/{id}/unapprove`, audit
  `refinement.unapprove`) makes it a draft again: who approved it and when are cleared, and who
  withdrew it and when are stored (`WithdrawnBy`, `WithdrawnAt`). The draft keeps its conversation,
  rules, decisions, hidden scenarios and their check, so it can be approved again as it is, have an
  open question answered, or be **sent back** to the chat with a reason (AC21) or started over.
- **Refused while the ticket's plan is approved or a run of the ticket waits or runs.** A run works
  from the spec; the person withdraws the plan's approval first (ADR-ky3x), which cancels a run that
  waits to start. A draft plan stays; once the spec is approved again, "Write plan again" replaces it
  (REQ-034 AC8).
- **Refused for a refinement approved with sub-tasks** (before ADR-d6mj): its draft would lose their
  keys. Such a ticket is refined again.
- **The tracker is not touched.** The spec comment and a new feature's issue stay as they are, and the
  workflow transition of the approval is not moved back. Approving again writes a **new** spec comment,
  which says that it replaces the earlier one, and creates no second issue. A new feature whose issue
  exists keeps its name and issue type: they are changed in the tracker.
- A withdrawn refinement still counts as written to the tracker for **discarding** (AC34): it cannot be
  discarded, since its comment or issue is in the tracker. An approval that stopped half-way is told
  apart from a withdrawn one by `WithdrawnAt`: a new feature's issue without a spec comment blocks
  editing only when no approval was withdrawn.

## Alternatives

- **Refine the ticket again.** Already possible, but it costs the conversation, the decisions and the
  check of the hidden scenarios for what is often one rule.
- **Withdraw and send back in one step.** Shorter, but a withdrawal to answer one open question or to
  hide one example would cost an agent turn and the rules. Send back stays one click away on the draft.
- **Edit the comment in the tracker.** A second write path on a person's second thought, and the old
  text would be gone from the issue's history; a new comment keeps both.
- **Move the workflow transition back.** The team's workflow may not allow it, and a person who
  withdraws to approve again in a few minutes does not want the ticket to wander.

## Consequences

- An approved spec is final only while a plan or a run depends on it.
- The issue can hold more than one spec comment; the latest is the one that counts, and it says so.
- A draft plan written from the earlier spec may no longer fit the new one; the person writes it again.
- `RefinementService` tells "approval stopped half-way" (edits refused, approve again) from "approval
  withdrawn" (edits allowed, discard refused) with two checks instead of one.
