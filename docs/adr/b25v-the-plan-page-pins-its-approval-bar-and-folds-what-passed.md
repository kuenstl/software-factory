# ADR-b25v: The plan page pins its approval bar and folds what passed

- **Status:** Accepted
- **Date:** 2026-12-12
- **Requirements:** REQ-034 (AC14, AC15)

## Context

A design critique of the plan page (product owner, 2026-12-12) found the problem ADR-0083 had fixed
on the refinement page. "Approve and start" was the last element of the page. The page read spec,
research findings, tasks, risk and scope, the five checks, and then a Run panel whose full-width
run-type list stood between the reader and the button. With the demo plan of two tasks the page
was about 2,130 px tall, and the button stood about 1.3 windows below the top at 1440 × 900,
2.8 windows at 1280 × 720 and 3.5 windows on a phone. Each open task added about 235 px more. The
head said "5 of 5 checks met", but the only thing left to do was out of sight. Editing a task near
the top meant a trip to the bottom for Save draft, since approval waits for a saved draft. When all
five checks passed, they still took about 250 px to say "Met" five times.

## Decision

- **The approval bar stays in view.** On a draft plan, a bar at the end of the draft sticks to the
  bottom of the window. It is the refinement page's approval bar (`.approval-bar`, ADR-0083) with
  the same styling. It says whether the plan is ready ("Ready to approve: 5 of 5 checks met", or
  the number met and the first check not met, or that unsaved changes must be saved before the
  checks run again). It also says what approval starts (the run type, the number of tasks and the
  highest risk), and holds Approve and start, Save draft, Write plan again, the unsaved-changes note
  and a refused write.
- **Saving is the next step while there are unsaved changes.** Then Save draft is the bar's primary
  button and Approve and start is quiet and disabled. Once the draft is saved, Approve and start is
  primary again.
- **What passed folds.** When all five checks are met, the plan review is one folded row, "5 of 5
  checks met", that opens to show the five checks. While a check is not met it is open.
- **The run type is a line, not a form.** The Run panel says which run approval starts, from which
  issue type, in one line, with a quiet **Change** that opens the run-type list. After approval the
  panel shows the run's state as before.
- **A floating bar stands apart from the page under it.** The first bar was a white panel with a plain
  hairline and the rest shadow, the same as the white panels scrolling under it, so it was hard to
  tell apart (product owner, 2026-12-12). The approval bars and the review page's post bar now take
  the Sidebar Mist as their fill, a Strong Hairline and the raised shadow, over a canvas fade like
  the answer box's, so the content fades out above the bar and the canvas shows below it.
- **The page keeps the bar's height free below a focused field.** `scroll-padding-bottom` is set
  while a bar is shown, so tabbing never hides a field behind it. This also applies on the
  refinement page.

## Alternatives

- **Moving the checks and the button to the top of the page:** the review order (spec, research,
  tasks, risk, checks) is the order in which a person decides (REQ-034 AC14). The button belongs
  after the review, but in view.
- **Making the status in the page head a button:** it would scroll to the bottom, but the action
  would still be out of view while the person reads the tasks.

## Consequences

- Refinement and plan, the two approval steps, look and behave the same.
- The plan page is shorter by the checks when they all pass, and by the run-type list.
- Folding tasks of a long plan was already in place (REQ-034 AC5) and is unchanged.
