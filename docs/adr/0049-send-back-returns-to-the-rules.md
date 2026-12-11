# ADR-0049: A draft sent back returns to the rules, with the reason for the agent

- **Status:** Accepted
- **Date:** 2026-12-11
- **Requirements:** REQ-002

## Context

The refinement draft has two ways out: approve it, or start over (which throws every answer
away). The workshop's gate summary shows a third: send the draft back with one sentence, and
the agent works on what the sentence says. A person who reads the draft and finds a rule
missing or wrong needs that third way. It must not cost them the answers that were fine.

## Decision

"Send back" is allowed on a draft as long as nothing has been written to Jira. It needs a reason
of one sentence or more. The refinement returns to the **Rules** step. The idea, the why and
every grilling decision stay. The rules, their examples, the spec, the hidden scenarios and the
sub-tasks are rebuilt from the answers that follow. The reason is kept in the answers
(`RefinementAnswers.SentBack`), so every later prompt of this refinement carries it to the agent
as delimited data. The chat shows it as the developer's message, and the audit log records it
as `refinement.send-back`.

## Alternatives

- **Let the person choose the step to return to.** That needs more UI and more rules about
  which answers survive. The rules are what a reason almost always concerns, because the
  examples and sub-tasks follow from them.
- **Only add the reason as a comment on the draft.** Then the agent never sees it, so nothing
  changes.
- **Return to the Examples step and keep the rules.** That cannot fix a missing or wrong rule,
  which is the most common reason to send a draft back.

## Consequences

- A sent-back draft costs the rules and examples to be confirmed again. The agent's
  suggestions make that a "yes" where nothing changed.
- The reasons stay in the prompt until approval, so a later round of questions does not forget
  them.
- Starting over still clears everything, the reasons included.
