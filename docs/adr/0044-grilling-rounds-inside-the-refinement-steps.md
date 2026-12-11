# ADR-0044: Grilling in rounds inside the refinement steps, decisions and open questions in the spec

- **Status:** Accepted
- **Date:** 2026-12-10
- **Requirements:** REQ-002, QUAL-004

## Context

REQ-002 and `factory/refinement/system.md` promised that the agent "grills" the developer
before it writes, but the state machine of ADR-0012 asked exactly one question per step and
moved on with whatever was answered. Ambiguities in a ticket (boundaries, edge cases, what
happens on error) therefore reached the spec unasked, and the unattended run guessed.

The steps themselves (idea, why it matters, rules, examples per rule) follow Example Mapping
and stay: they give one hidden `.feature` file and one sub-task per rule. Two question-first
techniques were considered: the `brainstorming` skill of obra/superpowers (one open question
at a time, then options) and the `grilling` skill of mattpocock/skills (rounds over a design
tree, every question with a recommended answer, facts looked up instead of asked). The
product owner chose grilling in rounds on 2026-12-10.

## Decision

- **Rounds inside each step.** Before the agent proposes a step's answer it may return a
  round (`AgentTurn.Round`): every question it can ask now, each with a title and a
  recommended answer worded so that "yes" accepts it. `RefinementConversation` records the
  reply per numbered line. The page shows the round in place of the answer box: each
  question offers Yes, Other (with its own field) and Leave open, with nothing preselected,
  so no recommendation is accepted unread; the page sends the choices as numbered lines.
  The step's answer is still the developer's, so ADR-0012's "the agent proposes, the machine
  decides" holds.
- **The machine bounds the grilling.** At most 3 rounds per step (per rule in the examples
  step); `RefinementPrompt.MayGrill` tells the agent whether it may ask, and a round sent when
  it may not is ignored.
- **Move on** turns the open round into open questions and ends the grilling of that step.
  Questions left out of a reply become open questions too.
- **Decisions and open questions are part of the spec**: two closing sections, rebuilt when
  an open question is answered in the draft, so they reach Jira and the bundle with the spec.
  Decisions about an example's rule are added to that rule's sub-task.
- **Definition of Ready** gains "Every open question is answered" (product owner, 2026-12-10).
- **Storage**: clarifications and the open round live in the `Answers` JSON column; the
  migration `GrillingClarifications` gives refinements saved before empty lists.

## Alternatives

- One question at a time (superpowers' brainstorming): more turns for the same decisions,
  and the developer cannot see which decisions belong together.
- Grilling after the developer's answer instead of before the proposal: catches a weak
  answer, but the agent would then have to rewrite an answer the developer already gave.
- A free design tree without fixed steps: closer to the grilling skill, but it loses the
  one-rule-one-scenario-one-sub-task shape and would supersede ADR-0012.
- Free-text replies interpreted by the model: friendlier, but the decisions would then be the
  model's reading, not the developer's words.

## Consequences

Refinements take a few more turns, and the spec says what was decided and by whom. The draft lists the decisions above the spec, so they stay in view. A model
that keeps asking is cut off after 3 rounds per step. The developer's reply to a round must
use numbered lines (one question excepted); a reply that answers nothing is refused with a
hint. The spec's text below "## Decisions" is rewritten when an open question is answered;
edits above it stay.
