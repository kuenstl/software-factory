# ADR-0071: The grilling round as tabs, proposals in the chat, and files attached in the answer box

- **Status:** Accepted
- **Date:** 2026-12-12
- **Requirements:** REQ-002 (AC7, AC16, AC23), REQ-037 (AC1, AC4, AC12, AC13)

## Context

A grilling round showed all its questions at once, each a fieldset with a row of option buttons, so
a round of four questions filled the window and pushed the conversation out of view. Context had
three ways in besides the chat: the paperclip in the answer box, an "Add file" button in the context
column and, where no answer is asked for, a one-line "Name an issue" field there too. A file was added
the moment it was picked, so the agent asked the current step again before the developer had said why
the file mattered. The product owner decided on 2026-12-12 to follow the pattern of the GitHub Copilot
CLI: proposals in the conversation, questions behind a row of tabs, files attached in the message box, and issues named in the chat
joining the context by themselves, with nothing to add context from in the side column. The agent's
proposal (Suggested answer, Proposed rules, Proposed examples) stood at the top of the side column, away
from the question it answered, which made the page hard to follow.

## Decision

- **A round is a row of tabs.** One tab per question, labelled with its short title and a mark for its
  state (chosen, left open, not chosen yet). One question shows at a time, its answers as a numbered list
  of option rows; the keys 1 to 3 pick one. Picking "Use the recommendation" or "Leave open" moves to
  the next question that has no answer yet. Send answers and Move on stay below the tabs, so a round the
  developer agrees with is still sent with one click. The tabs follow the ARIA tabs pattern (arrow
  keys, Home, End); the panels of the other questions stay in the page, hidden.
- **The proposal stands in the agent's turn.** The newest agent turn shows its words, then the
  proposal in a block with a green left edge, then Accept (and, for the idea and the why, Edit in
  answer box). Earlier proposals stay in their turns without buttons. Once the idea, the why or the
  rules are accepted, the side column lists them under "Agreed" as links that open to show the text
  (the rules with their examples). The refinement API adds the accepted `idea` and `why` for this.
- **Files go with the answer.** The paperclip and a drop on the page put files into the answer box as
  chips (name, size, an x to take one back). The browser reads them when they are attached and says
  at once when one is not a text, PDF or Word file. `POST /refinements/{id}/reply` takes them in a
  `files` list beside the answer. The orchestrator reads them first, and refuses the whole answer when one
  cannot be read, so nothing is half sent. When the answer is taken, they join the context before
  the issues the answer names, and the agent's next turn says which were added. A refused answer adds
  nothing and the chips stay. A grilling round has no answer box: there, and in a draft, a drop on the page adds the file
  at once, as before.
- **Nothing to add context from in the side column.** The "Add file" button and the "Name an issue" field
  are gone; the column lists the context and says how to add to it. `POST /refinements/{id}/context` and
  `/context/named` stay in the API for other clients.

This supersedes ADR-0053 only where it puts a one-line field for issues in the context column. The rest
of ADR-0053 stands.

## Alternatives

- **Keep the proposal in the side column, but bigger:** the eye still has to jump between the
  question and its answer.
- **Keep the list and fold answered questions:** still long on the first look, and the folded answers are
  harder to change than a tab.
- **Attach files at once, show them as chips:** the agent would still ask again before the answer
  that explains the file, and the chips would duplicate the context column.
- **Add the attachments with the context endpoint before sending the answer:** each file makes the agent
  ask the step again first, so the answer would reply to a question the developer has not seen.

## Consequences

- In a draft, an issue can no longer be named from the page: it is named in the chat while the agent
  asks, or added through the API. Files can still be dropped on a draft.
- A reply that carries files is larger; the browser already holds the file under the 10 MB limit (REQ-037 AC11).
