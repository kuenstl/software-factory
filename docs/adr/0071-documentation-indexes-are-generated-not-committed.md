# ADR-0071: Documentation indexes are generated, not committed

- **Status:** Accepted; `renumber` moving numbers after main's superseded by ADR-4gnq
- **Date:** 2026-12-12
- **Requirements:** QUAL-008

## Context

ADR-0061 generated the ADR index, the arc42 §9 decision log, the requirements index, the
functional traceability table and the API-notes list, and committed them. `.gitattributes` merged
those files with `union`, so two branches that each added a row kept both. That worked for
`git merge` on a developer's machine. GitHub's merge button and its conflict check did not apply
it: every pull request that added an ADR conflicted with the next one merged before it. On
2026-12-12 #84 conflicted twice in one hour with #81 and #83, each time only in the generated
tables.

Two branches can also take the same number. ADR-0061 left the later branch to rename its file and
its references by hand.

## Decision

This supersedes ADR-0061's "the four tables are committed between `BEGIN/END generated`
markers, `check` fails when one is stale, and `.gitattributes` merges them with `union`". The
rest of ADR-0061 stands: the ADR, requirement and API-notes files are the only source, and `new`
takes the next number.

- **`node tools/docs/docs.mjs generate` writes the five tables to `docs/generated/`**, which git
  ignores: `adr-index.md`, `decision-log.md`, `requirements-index.md`, `traceability.md` and
  `api-notes.md`. The pages that held them (`docs/adr/README.md`, arc42 §9,
  `functional-requirements.md`, `traceability.md`, `api-notes.md`) say where the table is now.
  The hand-written quality traceability table stays in `traceability.md`.
- **No pull request edits a shared table any more**, so a new ADR or requirement touches only its
  own file and the files it names.
- **`check` reads every file** as `generate` would (heading, its number matching the file name),
  fails when two files share a number, and fails when an ADR is superseded by one that does not
  exist. CI's docs job runs it and the tool's own tests (`node --test tools/docs/docs.test.mjs`).
- **`node tools/docs/docs.mjs renumber`** fixes a number clash. When one of the branch's own ADRs
  or requirements uses a number up to main's highest, all of them move, in their order, to the
  numbers right after main's. Their IDs and file names are then rewritten in the files the branch
  changed. It prints what it renamed and touched, because a reference the branch made to main's
  file of the same number moves too.
- **The `union` lines leave `.gitattributes`.**
- `DocumentationTests` checks the files instead of the tables: each ADR and requirement has a
  heading with its own number, a status and (ADRs) a date; a superseding ADR exists; no number is
  used twice. The quality traceability table is checked as before.

## Alternatives

- **Keep the tables and let a workflow on main regenerate and commit them.** Rejected: main is
  protected, and a bot that pushes to main is a second write path for documentation.
- **A workflow that merges main into every open pull request and renumbers.** Rejected: a bot
  then pushes to people's branches.
- **Date or random IDs instead of numbers.** Rejected for the same reason as in ADR-0061: about 60
  files and the code refer to `ADR-NNNN`.

## Consequences

- GitHub shows no index table. The file list of `docs/adr/` and `docs/requirements/functional/`
  is sorted by number and serves instead. Locally, one command writes all five tables.
- Two pull requests that take the same number no longer conflict in git. The later one fails
  `check` in CI once main has the other, and `renumber` fixes it. If both are merged before
  either CI run sees the other, main's next CI run fails `check` and the next change renumbers.
- `AGENTS.md`, QUAL-008 and arc42 §9 describe the new commands.
