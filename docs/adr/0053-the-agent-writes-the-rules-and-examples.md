# ADR-0053: The agent writes the rules and examples; issues named in the chat become context

- **Status:** Accepted; the one-line field for issues in the context column superseded by ADR-0071
- **Date:** 2026-12-11
- **Requirements:** REQ-002 (AC7, AC8, AC23), REQ-037 (AC1, AC12, AC13)

## Context

The rules and examples steps asked the developer to write EARS sentences and Given/When/Then lines
themselves. The agent's proposal stood in the answer box, so the chat read as a form to fill in, and in
demo mode a new feature got a placeholder rule ("The thermostat shall support …") the developer had to
rewrite. The developer knows the idea and the context; writing EARS is the agent's job. Context was added
through a separate field for issue keys and a file button above the chat, which pushed the conversation
down and duplicated what the developer often writes anyway ("works like ACME-102").

## Decision

- In the rules and examples steps the agent writes the proposal, and it is shown in the agent's turn. The
  answer box is empty. "Looks right" (or "yes") takes it; any other reply in plain words is feedback, kept
  in `RefinementAnswers.Feedback` until the step moves on, and the agent proposes the step again with it.
  The Copilot agent's prompt carries the feedback and tells it to write the rules itself; the demo agent
  builds rules from the idea and adds one rule or example per piece of feedback.
- Rules or examples written out in full are still taken, or refused with the form's hint when they do not
  parse; a proposal of the agent's that does not parse goes back to the agent instead.
- The orchestrator reads Jira keys and GitHub issues named in an answer or a new feature's description and
  adds them to the context through the same snapshot, limits and audit as adding by hand. The form for
  issue keys is gone; where no answer is asked for (a draft, an open round) a one-line field in the context
  column takes the same kind of text. Files are added by a paperclip in the answer box or by dropping them.
- The context moves to a column on the right of the conversation.

## Alternatives

- Keep the proposal in the answer box and only reword the question: still a form, and editing ten lines of
  EARS in a growing text box is the part developers skip.
- Let the agent turn the feedback into rules without a confirmation: the developer would not see what was
  written before the examples are asked.
- Detect issue keys in the browser and add them with the existing context endpoint: one more round trip
  before every answer, and the agent would ask the current step again before reading the answer.

## Consequences

- The developer answers in their own words throughout; EARS stays visible and is still checked (REQ-038).
- A key-shaped word that is no issue costs one lookup in Jira and is passed over silently.
- The demo agent's rules for new features are built from the first sentence of the idea; real proposals
  come from the Copilot agent.
