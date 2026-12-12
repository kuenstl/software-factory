# ADR-0083: The finished refinement folds its conversation and pins its approval bar

- **Status:** Accepted
- **Date:** 2026-12-12
- **Requirements:** REQ-002 (AC13, AC30)

## Context

A design critique of the refinement page (product owner, 2026-12-12) found the outcome hard to act
on. Once the last example was accepted, the draft was added below the whole conversation: in demo
mode the page grew to about 2,700 px, the page opened at the conversation's last turn, and "Approve
and write to Jira" stood about 1,000 px below the window, after the Definition of Ready, today's code,
the decisions, the rules and the sub-tasks. Every check was met, and the one thing left to do could
not be seen. The conversation itself had become history: its rules, examples and decisions stand in
the draft again.

## Decision

- **The conversation folds once the agent stops asking.** On a draft and on an approved spec the
  conversation is one folded line, "Conversation", with its number of turns; opening it shows every
  turn as before. The draft follows directly under the steps. Sending the draft back unfolds it
  again, since the agent asks once more.
- **The approval bar stays in view.** On a draft that is not approved, a bar at the bottom of the
  draft sticks to the bottom of the window, as the post bar of the review page does (REQ-026 AC12).
  It says whether the draft is ready ("Ready to approve: 6 of 6 checks met", or the first check not
  met), how many sub-tasks approval creates, and holds Approve, Save draft and Send back, the
  approval's progress (AC27) and the reason a write was refused.
- **The draft puts what needs the user first and repeats nothing.** Under the Definition of Ready come
  a new feature's name, the open questions (the only thing that can still block approval), the rules
  and scenarios (what approval writes), the check against today's code, the decisions (already
  settled) and the hidden scenarios. The list of sub-tasks is gone: each sub-task is titled with its
  rule's name and EARS sentence (REQ-002 AC26), so it said again what the rules panel says; the
  approval bar counts them, one per rule.
- **Opening a draft starts at the top.** The page no longer scrolls to the conversation's last turn
  when the agent is not asking; a draft that appears while the page is open is scrolled to.

## Alternatives

- **A sticky card in the side column:** the side column moves above the chat on narrow screens, so
  the action would leave the window exactly where space is shortest.
- **Moving the draft above the conversation and keeping both open:** still a long page, and the
  repeated rules and decisions would still stand between the user and the buttons.

## Consequences

- The answer box while asking and the approval bar on a draft take the same place, so the bottom
  of the window always holds what the user does next.
- A user who wants to reread the conversation opens it with one click.
