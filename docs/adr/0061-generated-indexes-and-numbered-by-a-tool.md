# ADR-0061: The ADR and requirement indexes are generated, and a tool takes the next number

- **Status:** Accepted; committing the generated tables superseded by ADR-0071; "`new` takes the next number" superseded by ADR-4gnq
- **Date:** 2026-12-11
- **Requirements:** QUAL-008

## Context

Every pull request that added an ADR edited the same three places: it took "the next number",
appended a row to `docs/adr/README.md` and appended a row to the arc42 §9 decision log. Two
branches open at once always conflicted there. A requirement had the same problem with its
index (`functional-requirements.md`) and its traceability row, one very long line in
`traceability.md` that almost every pull request touched (57 of the last 120 commits).

## Decision

- The ADR and requirement files are the only source. Title, status and date come from the ADR
  header, title, status, milestone and the new `Gherkin`, `Tests` and `Implementation` fields
  from the requirement header.
- `node tools/docs/docs.mjs generate` writes the four tables (ADR index, arc42 §9 log,
  requirements index, functional traceability) between `BEGIN/END generated` markers.
  `check` fails when one is stale; CI runs it before the build. `DocumentationTests` keeps
  checking that table and file agree.
- `node tools/docs/docs.mjs new adr|req "Title"` creates the file from its template under the
  highest number found in the working tree and on `origin/main`, plus one.
- `DocumentationTests` fails when two ADR or two requirement files share a number. Two branches
  that still pick the same number conflict on nothing in git; the later one renames its file
  and its references when the check fails.
- `.gitattributes` merges the four generated files with `union`, so rows added on two branches
  both stay; run `generate` after a merge.
- Node is already a dependency of the repository (`ui/`, `desktop/`), so the tool is a plain
  script without a build.

## Alternatives

- **Date or random IDs instead of numbers:** no collisions, but the `ADR-NNNN` references in
  about 60 files and in the code would all change.
- **A C# tool project:** one more project in the solution for a few string operations.
- **Only `merge=union`:** keeps appended rows, but not duplicate numbers or edited rows.

## Consequences

A new ADR or requirement touches its own file plus, after `generate`, the generated tables,
which merge by union. Editing a requirement's traceability touches only its own file. The QUAL
traceability table, `api-notes.md` and the composition root were still shared hand-edited files; ADR-0062 splits them.
