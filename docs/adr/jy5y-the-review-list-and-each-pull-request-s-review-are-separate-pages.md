# ADR-jy5y: The review list and each pull request's review are separate pages

- **Status:** Accepted
- **Date:** 2026-12-13
- **Requirements:** REQ-026, REQ-020
- **Supersedes:** the pull request list in the rail of [ADR-28zk](28zk-the-review-board-puts-the-pull-requests-and-a-file-tree-in-a-rail-beside-the-diff.md) and the address `/review?pr=<id>` of [ADR-0047](0047-review-board-files-viewed-one-pull-request.md)

## Context

The rail of ADR-28zk held the open pull requests above the shown pull request's file
tree. In use the list took the rail's best space: each row wraps its ticket title over
four lines in a 15–20rem column, so two or three pull requests filled the rail, the file
tree was pushed down and the list had to scroll on its own (REQ-026 AC14, #153). A
reviewer works through one pull request at a time and goes back to the list only between
them. The other stages already work as list and detail: the plans at `/plan` and
`/plan/<key>`, the runs at `/implementation` and `/implementation/<id>`.

## Decision

- `/review` is the list: every open factory pull request across the page's width, the
  runs of one ticket together under the ticket key with their comparison (REQ-026 AC10),
  each row with its open findings and how many of its files are viewed. Choosing a row
  opens the pull request's own page.
- `/review/<id>` is one pull request's review: a breadcrumb back to the list ("Review ›
  #53"), links to the previous and next pull request in the list's order, and the rail
  of ADR-28zk with only the file tree beside the diff.
- Older addresses, `/review?pr=<id>` and `/review#pr-<id>`, go on to `/review/<id>`. A
  pull request that is no longer open shows the error page that says so.

## Alternatives

- Keep the list in the rail and narrow it further: titles of agent-written pull requests
  are long, and the file tree still has to share the height.
- The list above the review (ADR-0047 before ADR-28zk): pushes the first diff line below
  the first screen, which ADR-28zk fixed.
- A drop-down picker in the review head: hides the comparison of the runs of one ticket.

## Consequences

- The list has room for the title, the progress and the run comparison on one or two lines.
- The file tree gets the whole rail.
- Going from one pull request to another is one click through the neighbour links, or two
  through the list.
