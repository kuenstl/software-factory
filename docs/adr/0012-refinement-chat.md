# ADR-0012: Refinement as a pure state machine, agents behind a port, one outbound writer

- **Status:** Accepted; the plan step superseded by ADR-0048; sub-tasks on approval superseded by ADR-d6mj
- **Date:** 2026-11-21
- **Requirements:** REQ-002, QUAL-002, QUAL-004, QUAL-006

## Context

The refinement chat must ask before it writes, follow fixed steps, draft a
spec with hidden scenarios, and on approval write to Jira through one audited
place. It has to work in demo mode without a model and with a Copilot agent
when one is available.

## Decision

- **State machine in Core:** `RefinementConversation` (steps idea, why,
  rules, examples per rule, plan) and `RefinementDraft` (spec, one hidden
  `.feature` per rule, one sub-task per rule, Definition of Ready) are pure.
  Example parsing and feature files are ported from agent-pipeline's
  `gherkin.ts` (`GherkinExamples`).
- **The agent proposes, the machine decides:** `IRefinementAgent` returns a
  question and a proposed answer for the current step. The draft itself is
  built from the confirmed answers, so the agent cannot add a rule or an
  example the developer did not send.
- **Two agents:** `DemoRefinementAgent` (curated proposals for the demo
  tickets) in demo mode; `CopilotRefinementAgent` when the Copilot SDK
  executor is enabled. It reuses `CopilotSdkRuntime` in the local source
  repository under a read-only `ToolPolicy`, and asks for one JSON object per
  turn. Both live in `Factory.Executors`, next to the other agent code.
- **One outbound writer:** `Factory.Core/Outbound/OutboundWriter` performs and
  audits every Jira write (failures too). An architecture test fails when any
  other source file calls a port's write method.
- **Approval** checks the Definition of Ready, creates one Jira sub-task per
  rule (product owner, 2026-11-20), then one comment with the spec and the
  sub-task keys. Hidden scenarios are stored in the refinement only.

## Alternatives

- Letting the model write the whole spec in one go: faster, but it would
  invent rules and skip the grilling the brief asks for.
- One session for the whole conversation: keeps the model's context, but a
  restart or a crash mid-conversation loses it; per-step sessions are simpler
  and the answers carry the context.
- Writing to Jira in a background job with retries: more robust, more moving
  parts; a failed write is audited and the draft stays unapproved, so the
  user can approve again.

## Consequences

A partial failure (some sub-tasks created, the comment failed) leaves those
sub-tasks in Jira and the refinement in Draft; approving again creates them
once more. Recorded as RISK-003.
