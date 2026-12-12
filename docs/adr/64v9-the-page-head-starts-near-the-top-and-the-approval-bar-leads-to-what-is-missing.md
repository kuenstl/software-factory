# ADR-64v9: The page head starts near the top and the approval bar leads to what is missing

- **Status:** Proposed; the guidance for unbound steps stays only for steps the factory could not write (ADR-phw6)
- **Date:** 2026-12-12
- **Requirements:** REQ-002, REQ-020

## Context

Feedback from using the refinement page (2026-12-12):

- While the agent asks, the head (breadcrumb, title, steps) is sticky with `top: -1.5rem` over
  2.5rem of padding: the first 24px of every scroll slide the whole head up before it sticks. It
  reads as the head moving.
- The column pads 40px above the breadcrumb, and the sidebar 22px above the brand; in the desktop
  app another 36px title bar sits above both. The space above the page's first line is empty.
- Approval needs a check against today's code (ADR-k99k), but its button sits in the "Today's
  code" panel far up the draft. The approval bar at the bottom of the window only says
  "Not yet: The hidden scenarios are checked against today's code"; nobody finds the button.
- When "Every hidden scenario step has a binding" is not met (ADR-0081), the draft shows a red
  check and nothing about what to do next.

## Decision

- One length, `--page-top`, pads the column above the page head and the sidebar above the brand:
  20px in a browser, 8px under the desktop app's title bar, 16px on narrow screens. The chat
  page's sticky head pads the same and sticks at `top: 0`, so it never moves while the chat
  scrolls. DESIGN.md says so.
- While a draft lacks the check against today's code, the approval bar holds **Check against
  today's code** as its primary button, in front of Approve (then quiet and disabled). The
  button in the "Today's code" panel stays.
- When the first check not met has a section in the draft (open questions, rules, today's code),
  the approval bar adds **Show me**, a link to that section.
- A checked scenario with an unbound step shows the step the runner named ("No binding for the
  step: …"), and the panel says what to do: add the step definition to the repository's Reqnroll
  steps on the base branch (with a stub of new code so it builds and the scenario fails today),
  show the example instead of hiding it, or send the draft back for examples in the words the
  step definitions know. Then check again.

## Alternatives

- **Run the check by itself when the draft is ready.** It takes as long as the tests and
  refreshes the mirror; starting it unasked on every change to a hidden example is costly, and
  ADR-k99k keeps it an explicit step.
- **No sticky head.** REQ-002 AC13 keeps the title and the steps in view while the chat scrolls.
- **Buttons that unhide the unbound example.** A check outcome names a feature file and a
  scenario title, not a rule and example index; matching them back is fragile for a hint the
  Hidden box under Rules and scenarios already gives.

## Consequences

- Every page starts 20px higher; screenshots in the docs may show more space than the app.
- The approval bar can show two primary-looking actions only in sequence: the check, then
  Approve.
- The fix for an unbound step remains work in the product repository; the page now says which.
