# ADR-0077: The recommendation as the first option, folding code lists, a wider refinement page

- **Status:** Accepted
- **Date:** 2026-12-12
- **Requirements:** REQ-002 (AC16, AC17, AC25)

## Context

A design critique of the grilling round (product owner, 2026-12-12) found the page wordy and
narrow. Each question showed its recommendation as a grey "Recommended: …" line, and below it an
option that only said "Use the recommendation", so the eye read the answer in one place and picked it
in another. The step count ("2 of 3") and the title repeated what the selected tab already said, and
the Move on hint was two sentences. The page kept to 72rem on any window: on a wide screen a third of
it stayed empty while the side column wrapped "In the code today" into twelve long bullets that pushed
the context out of view.

## Decision

- **The recommendation is the first option.** Its row shows a small "Recommended" label over the
  recommendation itself; the row grows with the text. The line above it is gone. The step count and
  the title stay in the legend for screen readers only; the tab shows them. The Move on hint is one short line.
- **"In the code today" folds.** One panel with two rows, "To change" (open) and "Already there"
  (folded), each with its count. Its note under them is one short sentence.
- **Shorter agent text.** The research asks for at most 6 lines per list of at most 12 words each
  (it was 8 short lines); the refinement instructions ask for one- or two-sentence questions and a
  one-sentence recommendation, since it now sits in an option row.
- **A sent round is not shown twice.** The round's turn in the thread keeps only its first line, as
  while it is open: the questions and recommendations are not repeated as a block. The developer's
  answer reads per question as its title and the decision itself: the recommendation's text marked
  "Recommended", their own words marked "Your answer", or "Left open", instead of "1. yes", "2. yes".
  The developer sees what they agreed to and can tell whether the next proposal contradicts it. The UI reads both from the turn's text; the API keeps the numbered lines.
- **A wider page.** The refinement page may grow to 84rem: the chat column up to 56rem (was 48rem),
  the side column between 17rem and 22rem (was 17rem), option rows up to 40rem.

This supersedes ADR-0074 only where it names the first option "Use the recommendation"; the rest of
ADR-0074 stands.

## Alternatives

- **Keep the line and rename the option "Yes":** still two places to read one answer.
- **Fold the whole side section:** what is to change is what the questions are about; it should be
  in view without a click.

## Consequences

- One look at the option list gives the question's answer; a long recommendation makes its row taller.
- The side column takes less room, so Agreed and Context stay higher in view.
- Lines beyond 56rem would be too long to read, so very wide windows still keep empty space on the right.
