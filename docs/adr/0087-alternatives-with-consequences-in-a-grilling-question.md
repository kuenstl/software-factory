# ADR-0087: Alternatives with consequences in a grilling question

- **Status:** Accepted
- **Date:** 2026-12-12
- **Requirements:** REQ-002 (AC16, AC17, AC20)

## Context

ADR-0044 gave each grilling question one recommended answer, after Matt Pocock's `grilling` skill:
"yes" accepts it, and a round the developer agrees with goes out with one click (ADR-0077). Copilot's
planning mode instead offers several options for a question, each with what it leads to. With only
one recommendation, a question that is a real trade-off ("reject a target out of range, or clamp it?")
reads as if there were no choice: the developer sees the agent's pick, not what else was possible, and
"Something else…" helps only when they already think of another answer. The spec then records what was
decided, but not what was turned down.

Options on every question would cost the other way: most questions are boundaries with an obvious
answer, where the model would invent filler options, and each round would take longer to read. The
product owner decided on 2026-12-12 to allow 0 to 2 alternatives per question, each with a one-line
consequence, only where the agent sees a real trade-off.

## Decision

- **A question may carry up to 2 alternatives.** `GrillQuestion` gains `Alternatives`, each an answer and
  a one-line consequence (`GrillAlternative`). The agent adds them only when the decision is a real
  trade-off; most questions have none. The factory keeps at most 2, drops one without an answer or the
  same as the recommendation or another alternative, and folds a consequence onto one line.
- **The recommendation stays first and chosen.** In the round's tabs the options are, in order: the
  recommendation (Recommended), each alternative with its consequence below it, Something else…, Leave
  open; the keys 1 to 5 pick. A round the developer agrees with is still sent with one click.
- **No new reply format.** Picking an alternative sends its answer as the numbered line ("2. Only on
  weekdays"), so the API and other clients need nothing new. A line that matches an alternative's answer
  (ignoring case and a final full stop) records the alternative's own text as the decision.
- **Turned-down options are kept.** A clarification stores its alternatives in the `Answers` JSON column.
  The spec's decision for a question with alternatives says what it was chosen over ("Weekends: Only on
  weekdays (instead of: Yes, every day of the week.)"); an open question lists its alternatives after
  its recommendation, and the draft offers each as a button next to Accept recommendation.
- **The round's turn in the thread** gains a line per alternative ("   Or: <answer> — <consequence>"),
  and a sent answer that picked one reads as that alternative, marked "Alternative".

This extends ADR-0044 and ADR-0077; their one-recommendation round still holds for every question
without alternatives.

## Alternatives

- **Options on every question (Copilot's planning mode):** most questions have one sensible answer, so
  the model would make up weak options, and every round would read slower.
- **Options instead of a recommendation:** the developer would have to read and pick every question;
  one-click agreement (ADR-0077) would go.
- **A letter per option in the reply ("2. b"):** shorter, but a new reply format for every client, and a
  reply "b" written in one's own words would be misread.

## Consequences

- A trade-off shows as one, and the spec says what was turned down, for the plan and the review.
- A round with alternatives is longer; the limit of 2 and "only for a real trade-off" in the prompt keep
  it short. The keys hint names the options' count.
- The migration `GrillingAlternatives` gives clarifications saved before an empty list of alternatives.
