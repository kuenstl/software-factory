# ADR-z93g: Critic rounds run inside the implementing run, on the base commit plus the patch so far

- **Status:** Accepted
- **Date:** 2026-12-15
- **Requirements:** REQ-mj26, REQ-007, REQ-013, REQ-014, QUAL-001, QUAL-004

## Context

The review station (REQ-007) reviews a pull request only after it is open, so every finding its
critics keep reaches people, and each fix is another review round started by a person (REQ-nj7d).
REQ-mj26 lets the implementing run meet its critics first: review the verified patch, have the
implementer fix what code can decide, and escalate to a person what only a person can decide.

Three questions: where the rounds run, what an executor starts from in a round, and how the
factory tells a fix it may take on its own from one a person must see.

## Decision

- **Inside the run.** The rounds are part of the run that implements the ticket, between
  verification and publishing (`NightRunner.Critics.cs`). They are not runs of their own: a
  round is not planned, does not count toward `maxRunsPerNight`, and adds its tokens and time
  to the run. A round that fails is discarded and never fails the run; the last verified patch
  is what is pushed.
- **The same critics.** The rounds review the patch with `ReviewService.ReviewDiffAsync`, the
  code the review station runs on a pull request: the same hunks, context, spec section, two
  passes and agreement. The pull request is still reviewed once it is open, so its review board
  is as before; findings that match an escalation carry its reason.
- **Base commit plus patch.** A round's workspace is the run's base commit with the patch so
  far applied and not committed (`WorkspaceInfo.StartPatch`). Executors already diff against the
  base commit, so a round returns the whole change, which the guard and the verifier check as
  they check any run. The Copilot SDK and Claude executors `git apply` it after the checkout; the
  build-agent executor ships it as `agent/start.patch` in the bundle zip and the agent script
  applies it after the clean checkout, before the agent starts. Nothing is pushed before the
  pull request.
- **Fixed rules decide who fixes.** A finding in a high-tier risk zone or about the spec is
  escalated at once; a finding that is minor or worse with medium or better confidence goes to a
  fix round; the rest are notes. After the rounds, what would still go to a fix round is
  escalated. A round that changes tests or a public C# declaration ends the rounds and is
  escalated for the run. The rules live in `CriticRules` (Core, pure) and are not configurable;
  only the number of rounds is.
- **The prompt is the team's.** `factory/review/fix-critics.md` sits next to the reviewer's
  instructions: the team writes the critics and the fix prompt; code runs the rounds.

## Alternatives

- **Push the branch first and fix with commits, as a review fix does (ADR-wkm7).** It would put
  unreviewed code on a remote branch and need one push per round; a branch is pushed only once
  the rounds are over. ADR-wkm7 turned down "base commit plus patch" because a build agent could
  not check out a commit no remote has; shipping the patch in the bundle zip avoids the commit.
- **Rounds as runs of their own, like review fix runs.** The pull request would have to wait for
  other runs, the run planner and the night limit would count them, and a failed round would show
  as a failed run of the ticket.
- **The implementer runs the critic prompts itself (self-review in its own session).** The critic
  would have seen how the code was written (REQ-007 AC3), and nothing outside the agent would
  count rounds or decide what to escalate.
- **Configurable escalation rules.** The four rules are the workshop's; a team that wants fewer
  escalations raises or lowers zones in `risk-zones.yaml`. A rule engine would be one more thing
  to learn and to get wrong.

## Consequences

- A run with findings costs up to `criticRounds` more executor sessions and two reviewer passes
  per hunk per round. `criticRounds` is per run type, so a team turns it on where it pays.
- The pull request is reviewed once more after the rounds; with the same critics that review
  mostly finds what the last round left, now with a reason a person must decide.
- The public API rule is a line check on C# declarations, not a compiler's view; a declaration
  split over lines or another language's declaration is not seen. The patch guard and the
  reviewer still look at the change.
- The executors and the agent script gain one input, the start patch; it is the run's own
  patch, already through the guard.
