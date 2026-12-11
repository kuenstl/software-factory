# ADR-0045: The Plan station finds the files to change; refinement ends with the examples

- **Status:** Accepted
- **Date:** 2026-12-11
- **Requirements:** REQ-002, REQ-034, REQ-011

## Context

The refinement chat ended with a step called "Plan" (ADR-0012), carried over from
agent-pipeline's "epic plan". All it did was collect impact files: the files an agent should
start with. Since ADR-0040 there is a real Plan station (station 2) whose research step reads
the repository for the files, patterns and risks of a change, and whose tasks each name their
files. Two places asked the same question, the refinement's step shared its name with the
next station, and the Definition of Ready demanded a file list from people who were busy
deciding *what* to build, not *where*. The product owner chose on 2026-12-10 to move the
question to the Plan station.

## Decision

- **Refinement ends with the examples of the last rule.** The steps are idea, why it
  matters, rules and examples per rule (Example Mapping); then the draft is built.
- **The Definition of Ready no longer asks for an impact file.** It keeps why it matters, a
  rule, an example per rule, and every open question answered.
- **Research finds the files.** `PlanningPrompt` no longer carries impact files; the research
  session reads the repository, and the plan's tasks name the files (check 2 of the plan
  review already demands that every task names one).
- **The bundle's `impact-files.txt` comes from the approved plan**: the files of its tasks,
  each once, in task order (`PlanReview.Files`). A run without a plan (report runs) falls
  back to the refinement's stored impact files, which only older refinements have.
- **Older data keeps working.** `RefinementStep.Plan` and `Refinement.ImpactFiles` stay: a
  refinement saved at the plan step still finishes with its next answer, and its files still
  reach a report run's bundle. Nothing new writes them.

## Alternatives

- Rename the step to "Impact files" and keep it in refinement: the smallest change, but it
  keeps asking for code locations before the code is researched, twice.
- Let research write a separate impact-file list next to the tasks: one more list to edit and
  keep in step with the tasks; the tasks' files already say it.

## Consequences

Refinement is one step shorter and stays about behaviour. The plan review becomes the one
place where files are named and checked. A ticket without curated demo data gets a plan whose
tasks name no files in demo mode; check 2 fails until the developer adds them, which is what
the check is for.
