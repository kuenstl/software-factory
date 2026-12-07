# ADR-0014: Risk-based review per hunk: zone first, two fresh reviewer passes, posting only on request

- **Status:** Accepted; "the zone always wins" is superseded by ADR-0018
- **Date:** 2026-11-22
- **Requirements:** REQ-007, REQ-005, QUAL-004, QUAL-006

## Context

Reviewers should spend their attention where the risk is. The brief asks for
hunks with their surrounding method, a tier from the team's risk zones before
any AI judgement, a reviewer that never saw the implementation, two
independent passes whose agreement filters noise, and posting to Bitbucket as
a separate, explicit step. It must run in demo mode without a model.

## Decision

- **Pure rules in Core** (`Factory.Core/Review`): `DiffHunks` (hunks with
  new line numbers), `CodeContext` (enclosing C# member by declaration and
  braces, else 5 lines around), `PathGlob`, and `ReviewRules`: tier, signals,
  agreement and the matching spec section.
- **The zone always wins.** A file matching a zone gets that zone's tier; the
  reviewer's tier is used only for files no zone covers, and the size only
  when neither applies. The reviewer's tier is still shown, so a disagreement
  is visible ("the reviewer said high; the zone wins").
- **Fresh sessions with a narrow input.** `IHunkReviewer` gets a
  `HunkReviewRequest`: hunk, context, spec section, acceptance criteria and
  `factory/review` instructions, nothing else. The type has no field for the
  run report, so a reviewer cannot be given it by accident.
  `CopilotHunkReviewer` opens a new session per call with no tools; pass 2
  reverses the order of the data and may use another model
  (`ReviewSecondPassModel`).
- **Agreement:** same file, lines at most 2 apart; the lower severity and the
  first pass's reason are kept. Dropped findings are counted and shown.
- **New file versions from the local mirror:** `GitPatchedFiles` applies the
  pull request's diff to a clean clone at the run's base commit. Bitbucket's
  file API is not used, so no new Bitbucket call needs verifying.
- **Posting is explicit.** `ReviewService.PostAcceptedAsync` posts accepted
  findings as anchored line comments through `OutboundWriter`, as the person
  who clicked. `autoPost` in `risk-zones.yaml` (empty by default) lets a team
  post chosen tiers as `factory` right after the review.
- **When it runs:** after the night runner opens a pull request (a review
  failure is audited and does not fail the run), and on "Review again".
  A new review replaces open findings and keeps decided and posted ones.

## Consequences

- With the demo `risk-zones.yaml` every file matches a zone, so the
  reviewer's tier never decides in the demo; it is visible on the board.
- `CodeContext` is a heuristic for C#. Other languages get the lines around
  the hunk until a parser is added.
- Each hunk costs two reviewer sessions; large pull requests are slow with a
  real model.
- The `DemoHunkReviewer` knows the thermostat's night rule only. It exists to
  show the mechanics, not to review real code.
