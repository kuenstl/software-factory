# ADR-0051: Approving a plan starts its run; the Jira issue type picks the run type

- **Status:** Accepted
- **Date:** 2026-12-11
- **Requirements:** REQ-003, REQ-010, REQ-034, REQ-024, REQ-025, REQ-028, REQ-029

## Context

After ADR-0040 a run started only from the "Start runs" page: pick tickets with an approved
plan, pick one of eight run types by its slug, pick prompt versions, pick an executor. In the
workshop this read as odd. The plan was just approved by a person; the run type follows from the
kind of ticket (a bug gets `fix-bug`, a story `implement-ticket`); the prompt version and the
executor have defaults that nobody changes outside an experiment. Report runs (triage, tech-debt
scan, retrospective) need no plan at all and were hidden in the same form.

## Decision

- **Approving a plan starts its run** with the plan's run type, that run type's
  `defaultPromptVersion` and the first configured executor. A refused start (night limit, no
  executor) leaves the plan approved; the plan page offers "Start run" to try again.
- **The Jira issue type picks the run type.** `run-types.yaml` lists `issueTypes` per run type and
  a `defaultRunType`; `RunTypeChooser` applies them. The plan stores the choice when it is written,
  shows it in words, and a person can change it while the plan is a draft.
- **Report runs start with one button where their task lives**: "Triage" on a ticket's refinement
  page, "Scan tech debt" and "Run retrospective" on the metrics page.
- **The old form becomes the Prompt lab**, linked from the metrics page, for A/B experiments with
  several prompt versions.

## Alternatives

- One "Start run" button after approval: one more click with no decision behind it.
- The planning agent proposes the run type: not reproducible, and the issue type already says it.
- Keeping the form as the main path: the reason for this decision.

## Consequences

- `Ticket` stores the Jira issue type; `ImplementationPlan` stores its run type (migration
  `RunTypeFromIssueType`). Plans written before have no run type; they get the one their
  ticket's issue type picks.
- The approve endpoint answers with the plan and the reasons a start was refused.
- The Start runs page leaves the navigation; the Implementation page points to the plans.
