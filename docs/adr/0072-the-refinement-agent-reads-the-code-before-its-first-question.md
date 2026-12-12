# ADR-0072: The refinement agent reads the code before its first question and again for the rules

- **Status:** Accepted
- **Date:** 2026-12-12
- **Requirements:** REQ-002

## Context

The refinement agent may read the repository (REQ-002 AC4, AC16), but nothing makes it do so
before it asks. It grills the developer about behaviour the code already has, and proposes
rules that hold today. The developer wants the code checked by default as soon as the ticket
or the new feature's first message states what is wanted: roughly, not in detail, so that the
chat asks only about what is new.

The check against today's code (ADR-0050) does not help here: it runs the hidden scenarios,
which exist only once the draft does. Naming the files to change is the Plan station's job
(ADR-0048).

## Decision

- When a refinement starts, from a ticket or from a new feature's first message, and when it
  starts over, the service refreshes the mirror and asks the agent for one **code research**
  turn before the first question. The input may be one sentence then, so the lists are rough.
- When the chat reaches the rules (after the why is answered, or after a send-back), the agent
  **reads the code again** with the idea, the why, the decisions, the send-back reasons and its
  earlier lists, and replaces the lists (decided by the product owner on 2026-12-12). This is
  where "already there" matters most: the agent is about to write the rules. Feedback on the
  rules and the examples does not read again, so the lists do not change while the developer
  answers.
- The stored lists record when they were read (`ResearchedAt`: Idea or Rules). The agent reads the repository read-only and answers with
  two short lists: **already there** (what the code does today that the ticket touches) and
  **to change** (roughly what is missing). It names behaviour and areas, not files.
- The lists are stored with the answers (`RefinementAnswers.Existing`, `Changes`) and reach
  the agent with every later prompt. The instructions say: never ask about or propose a rule for
  what is already there unless the ticket changes it.
- The chat shows the lists in the side column under **In the code today**, with a note on when
  they were read. A restart researches again from the start.
- A research turn that fails does not block the refinement: it goes on with the lists of the
  read before, if any, and the side column says the code could not be read (again).
- `IRefinementAgent.ResearchAsync` has a default that finds nothing, so an agent that does not
  research still works.

## Alternatives

- **Only tell the agent in `system.md` to read the code first.** Nothing would show the developer
  what the agent found, and nothing would keep the finding for later steps.
- **Research only once, after the idea is accepted.** The idea step itself would still ask
  about what is already built.
- **Research only once, at the start.** A new feature often starts with one sentence; the
  lists would stay as rough as that sentence.
- **Research after every answer.** Slow, and the lists would change while the developer answers.
- **Run the hidden-scenario check automatically.** There are no scenarios before the draft.

## Consequences

- Starting a refinement, and reaching the rules, each take one more agent turn (up to five
  minutes with Copilot).
- The lists are a rough guide for the chat; the Plan station still researches the files.
- Demo mode has curated lists for the demo tickets; for a new feature it lists the settled idea
  as the change at the rules.
