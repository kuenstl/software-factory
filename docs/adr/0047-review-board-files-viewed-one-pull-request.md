# ADR-0047: The review board shows one pull request at a time and marks files viewed

- **Status:** Accepted; the list above the pull request superseded by ADR-28zk, its address by ADR-jy5y
- **Date:** 2026-12-10
- **Requirements:** REQ-026, REQ-007
- **Supersedes:** the "Reviewed" marks per hunk and the meaning of `j`/`k` and `r` in [ADR-0026](0026-review-first-diff-view.md)

## Context

The review board stacked every open factory pull request on one long page and let
the reviewer mark single hunks reviewed ("0 of 2 hunks reviewed"). Reviewers asked
which pull request they were in, what "Review" does and why progress is counted in
hunks: they think in files, the way pull request tools mark a file viewed. The
button "Review" runs the AI reviewer, which read as if it started a human review, and
the page did not say that findings come only from the AI reviewer passes.

## Decision

- The board shows one pull request at a time. A list above it names every open
  factory pull request, the runs of one ticket grouped under the ticket key with the
  run comparison of REQ-026 AC10, each with its open findings and files viewed. The
  choice lives in the address (`/review?pr=<id>`); `#pr-<id>` still chooses one, so
  older links keep working.
- The hunks of a pull request are shown under one head per file, in the order of each
  file's riskiest hunk. The file head carries a "Viewed" toggle; a viewed file folds.
  Marks live in `localStorage`, keyed by pull request, review time and file path, so a
  new review starts unmarked (as in ADR-0026). Marks under the old per-hunk key are
  ignored.
- `j`/`k` step through files and `r` marks the current file viewed; `n`, `a`, `d` and
  `u` keep their meaning and skip findings of viewed files.
- The action that runs the reviewer reads "Run AI review", and the page says in one
  line that findings come from two independent AI reviewer passes and only accepted
  findings are posted. Reviewers still cannot write their own line comments (REQ-026,
  out of scope).

## Alternatives

- Keep per-hunk marks and only change the wording: the tally would still count a unit
  reviewers do not think in, and a file with five hunks would need five marks.
- Keep all pull requests stacked and add a jump list: the page stays long and the
  keyboard still walks across pull requests.
- A page per pull request (`/review/<id>`): a second route and loader for the same data
  the board already has; a query parameter is enough.

## Consequences

- One pull request is in view, so posting, the tally and the keyboard always apply to it.
- Hunks repeated from another run of the same ticket still fold, compared with the runs
  listed above it in the list, even though only one run is shown.
- Marks made before this change are lost once; they were per browser and per review anyway.
