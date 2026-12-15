# ADR-p7zj: Open questions of a plan are answered on the plan

- **Status:** Accepted
- **Date:** 2026-12-15
- **Requirements:** REQ-034, QUAL-004

## Context

REQ-034 AC7 sent a plan's open questions "back to refinement": check 5 said "answer it in the
refinement" and the plan page linked there. But a plan is only written from an approved
refinement, and an approved refinement takes no more answers. The planning agent reads the code,
so it finds questions the refinement could not see; the person then had no place to answer them,
and the only way out was deleting the question by hand, which loses the answer the run needs.

## Decision

- **A person answers an open question on the draft plan.** The question leaves `OpenQuestions`
  and becomes a **decision** of the plan (`ImplementationPlan.Decisions`: question, answer, who
  answered), audited as `plan.answer`. Check 5 counts only unanswered questions and now says
  "answer it on the plan".
- **Decisions bind the run.** `plan.md` in the context bundle ends with a `## Decisions` section,
  so the implementing agent reads the answers next to the tasks.
- **A rewrite keeps them.** "Write plan again" and "Split" give the decisions to the planning
  agent as delimited data (QUAL-004); the agent plans with them, and a question it asks again
  that is already answered is dropped.
- **An answer that changes the spec still goes through refinement**: the page links to the
  ticket's refinement to refine it again, which needs a new plan (REQ-034 AC8).

## Alternatives

- **Reopen the approved refinement for the question.** Clean in theory, but it throws away the
  approval, the hidden scenarios and the step definitions for what is usually an implementation
  detail ("which class holds the clock?"), and a new refinement needs a new plan.
- **Only change the wording and let a person delete the question.** Leaves the answer nowhere:
  the run would not know it.

## Consequences

- A plan holds answers that are not in the spec. They are visible on the plan page and in
  `plan.md`, so a reviewer of the pull request sees them; a team that wants them in the spec
  refines the ticket again.
- One more JSON column on `Plans` (migration `PlanDecisions`).
