# ADR-pr4m: The review diff drops line numbers and puts files with findings first

- **Status:** Accepted
- **Date:** 2026-12-12
- **Requirements:** REQ-026, REQ-007
- **Supersedes:** the line numbers of the diff view in [ADR-0026](0026-review-first-diff-view.md)

## Context

The diff view of ADR-0026 gives every line two columns of line numbers (old and new) before
its `+`/`-` marker. A reviewer works from the findings, which sit below their line, not from
numbers: the columns take about 7rem of every line and push the code to the right. A
screenshot from a review also showed neighbouring lines drawn over each other: a context line
had the class `context`, and the refinement page's `.context` rule made it sticky. The file
order put the riskiest file first, but a pull request often starts with test files and step
bindings that carry no finding, so the reviewer scrolls past them to reach what needs a
decision.

## Decision

- Diff lines show the `+`/`-` marker and the code, no line numbers, in both layouts. A line
  is a flex row with a fixed height of one line, so an empty line keeps its place. The API
  still gives the `@@ -old +new @@` header (REQ-026 AC7), the hunk header still shows it,
  and a finding whose line is not in the diff still names its line number.
- A line's kind is a prefixed class (`line-context`, `line-added`, `line-removed`,
  `line-blank`), so no page-level rule such as `.context` reaches a diff line.
- The file tree and the hunks come in this order: files with findings first (open or
  decided, so a decision never moves a file and the reviewer's place stays put), then the
  other files, then test files (a path with a `test` or `tests` folder, a `.Tests` project,
  a `.test.`/`.spec.` file, a `*Tests.cs` or `*Test.java` file, a `_test.go` or `test_*.py`
  file, or a `.feature` file). Within each group the order of ADR-28zk stays: folders by
  their first file, files by their riskiest hunk.

## Alternatives

- Keeping line numbers and only fixing the class clash: fixes the overlap, but keeps the
  columns the reviewer does not read.
- Line numbers on hover only: a second way to show the same thing, for little gain.
- Folding test files: hides code the reviewer may still need to read; moving them below is
  enough.

## Consequences

- Code starts right after the marker; unified lines need less sideways scrolling.
- A reviewer who wants a line number reads it from the hunk header and counts, or opens the
  file in the pull request.
- A test file with an open finding comes first like any other file with a finding.
- The `+`/`-` marker stays, so colour is still never the only signal (DESIGN.md).
