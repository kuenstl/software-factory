# ADR-0026: A review-first diff view with findings at their lines

- **Status:** Accepted; per-hunk marks and `j`/`k`, `r` superseded by ADR-0047; line numbers superseded by ADR-pr4m
- **Date:** 2026-12-07
- **Requirements:** REQ-026, REQ-007, REQ-020, QUAL-004

## Context

The review board of REQ-007 lists hunks by risk, but shows each diff as plain text in a
closed block and the findings apart from the lines they name. Review-first diff viewers
for changes written by coding agents, such as Hunk (github.com/modem-dev/hunk), show a
multi-file review with a file sidebar, unified or split layout, notes next to the changed
lines and keyboard navigation. Our board already has the data for that: each hunk's diff
starts with its `@@ -old +new @@` header and each kept finding names a line of the new file.

## Decision

- The Svelte review board draws each hunk with a small diff view of our own
  (`ui/src/lib/diff.ts`, `components/DiffView.svelte`): line numbers, `+`/`-` markers,
  word highlights within changed lines, unified or side by side, and kept findings with
  their Accept and Dismiss buttons below their line.
- A file list beside the hunks and keyboard shortcuts (`j`/`k`, `n`, `a`/`d`, `r`, `u`).
- "Reviewed" marks and the layout choice live in the browser's `localStorage`; marks are
  keyed by pull request, review time and hunk, so a new review starts unmarked.
- No new API: the UI parses the hunk text the API already returns (REQ-026 AC7).
- Diff lines are the one place where colour tints content: added lines take a pale
  green, removed lines a pale red, always with the `+`/`-` marker so colour is never the
  only signal (DESIGN.md, "Diff lines"). The tints are role tokens in both themes.
- No diff or highlighting library: the parsing is a few small pure functions with tests,
  and text is rendered as Svelte text nodes only.
- Syntax highlighting comes from a small tokenizer of our own (`ui/src/lib/syntax.ts`)
  that returns text pieces with a kind (keyword, type, string, number, comment, key, tag);
  the view lays the word diff over them. It knows the languages of REQ-026 AC9 by file
  extension. Its colours are `--syntax-*` role tokens in both themes, never the brand green.

## Alternatives

- Embedding Hunk itself: it is a terminal application (OpenTUI) and cannot run in the
  desktop app's web view or a browser.
- A diff library such as diff2html, or a highlighter such as Shiki or highlight.js: they
  render HTML strings, which REQ-020 AC3 forbids, and add a dependency to verify and update.
- Reviewed marks on the server: needs a model change and a decision on whose marks count;
  left out until a team asks for it.

## Consequences

- The board can be worked from the keyboard and findings are read where they apply.
- Word highlights are a simple token comparison, not a full diff algorithm; long lines
  that changed throughout are highlighted as a whole.
- Syntax highlighting is approximate: it does not parse, so a string or comment that
  starts before the hunk, or a multi-line string, may be coloured wrongly. A new
  language is a keyword list and an extension in `syntax.ts`.
- The Blazor review page stays as it is until it is removed.
