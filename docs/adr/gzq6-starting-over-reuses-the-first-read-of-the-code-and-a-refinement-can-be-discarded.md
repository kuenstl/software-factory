# ADR-gzq6: Starting over reuses the first read of the code, and a refinement can be discarded

- **Status:** Accepted
- **Date:** 2026-12-13
- **Requirements:** REQ-002, REQ-037

## Context

A design critique of the refinement page (2026-12-13) found two gaps:

- **Start over took long and said nothing.** After the confirmation the page only disabled its
  buttons and kept showing the old conversation until the request returned. The request does as much
  as a first start: the agent reads the code (ADR-0073), then writes its first question. With a real
  agent that is two agent sessions, often minutes. ADR-0082 had left start over out of the activity
  the chat shows.
- **A refinement could not be removed.** A new feature that was given up stayed on the Refine page and
  in Needs you forever. A ticket's refinement could only be started over, which cost another agent run.

## Decision

- **Starting over shows its progress.** The page sends an activity key with the restart (ADR-0082). Once
  the developer confirms, the conversation and the draft leave the page at once, and the agent's activity
  shows in their place until its first question arrives.
- **Starting over reuses the first read when nothing it read has changed.** The first read depends only
  on the base branch's head, the ticket's text (a new feature's name and first message) and the context;
  the answers are empty before the first question. A successful first read is kept in the answers
  (`FirstRead`, which starting over does not clear) with a SHA-256 key over those inputs. Starting over refreshes the mirror, computes the key
  again and, when it matches, takes the kept lists instead of asking the agent to read again. Starting
  over then costs one agent turn instead of two. A changed head, ticket or context, or no kept read
  (it failed, or the refinement is older than this decision), reads again as before.
- **Discard deletes the refinement.** `DELETE /api/refinements/{id}` deletes the row: conversation,
  draft, hidden scenarios and context. A ticket goes back to not refined, and a new feature is gone.
  Discarding is refused once the refinement is approved, or once an approval wrote to the tracker
  (the same check as Send back): that work has to be finished by approving again. Nothing is written
  to the tracker. The audit log records `refinement.discard` with the user, the subject and the
  feature's label, so what was given up can still be found.
- The page offers Discard as a quiet button beside Start over and asks first. The dialog's action is
  the only destructive button in the design system (`DESIGN.md`).

## Alternatives

- **Soft delete (an archived state).** Every query of refinements (lists, Needs you, the latest of a
  ticket, plans) would have to skip it, for a state nobody asked to see again. The audit log already
  keeps the fact.
- **Starting over without any read, keeping the lists as they were.** Faster still, but the lists
  could then describe code, a ticket text or a context that has changed since, and the page shows
  them as today's code.
- **Answering start over at once and asking the agent in the background.** It would return quickly,
  but the chat has no background turns: every turn is one request (ADR-0082), and live updates would
  have to carry the agent's question. The page shows the progress instead.

## Consequences

- Starting over usually costs one agent turn; the page says what the agent does meanwhile.
- A discarded refinement cannot be restored. A request still running for it (a turn in another tab)
  fails when it saves.
- The kept read lives in the refinement's answers (JSON), so no column is added; the migration only records the model.
