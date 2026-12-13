# ADR-d6mj: Sub-issues at plan approval, from plan tasks, by plan size

- **Status:** Accepted
- **Date:** 2026-12-13
- **Requirements:** REQ-034, REQ-002, REQ-010, QUAL-006

## Context

Approving a refinement created one tracker sub-task (Jira) or sub-issue (GitHub) per rule of the
spec (REQ-002 AC10, decided by the product owner on 2026-11-20). The Plan station came three
weeks later (ADR-0040). It turns the approved spec into small tasks, and it is where a team
expects the work to be split. ADR-0040 kept the per-rule sub-tasks and rejected writing the
plan's tasks to the tracker, because a second set would need a sync for every edit of the plan.

Users read the per-rule sub-issues that appeared during refinement as planning that had already
happened. A sub-issue per rule says *what* the system must do. The plan's tasks say *how* the
change is made, and those are what a person expects to track. A small change (one task, one
commit) needs no sub-issues at all.

## Decision

- **Sub-issues are written when the plan is approved**, not when the refinement is approved. An
  approved plan is never changed again (REQ-034 AC8), so the sub-issues need no sync.
  Refinement approval writes the spec comment (and a new feature's issue) only.
- **What they come from is the team's choice** in an optional `factory/sub-issues.yaml`:
  `from: plan-tasks` (default, one per task: title, rules, files, check, size), `from: rules`
  (one per rule, as before: the draft's sub-tasks) or `from: none`.
- **Only a plan of some size gets sub-issues**: at least `minTasks` tasks (default 2). Size is
  the number of tasks, since a task is sized to fit one commit.
- The list is fixed on the plan before the first write (`ImplementationPlan.SubIssues`). Each
  write goes through `OutboundWriter` and its key is saved at once, so a failed approval is
  finished by approving again without writing anything twice. Once a write happened, the plan
  can no longer be edited.
- A refinement approved before this decision already has its sub-tasks; its plan writes none.

This replaces the product owner's decision of 2026-11-20 in REQ-002 AC10 and the alternative
"Tasks as Jira sub-tasks" that ADR-0040 rejected.

## Alternatives

- Keep the sub-tasks at refinement approval and only make them optional: leaves the split in
  the wrong step.
- A checkbox on each approval: a decision a team makes once, not per ticket; the size rule
  covers the case where a small change needs none.
- Measuring size by task points (S=1, M=2, L=3) or by rules: harder to explain, and a task is
  already one commit.
- Syncing sub-issues while a plan is a draft: needs updates and deletions in the tracker for
  every edit; writing once at approval avoids them.

## Consequences

- The refinement's spec comment no longer lists sub-tasks; it says they follow with the plan.
- A ticket refined again gets a new plan and new sub-issues; the earlier ones stay in the
  tracker for a person to close.
- The plan page says before approval what approval writes, and lists the keys afterwards.
