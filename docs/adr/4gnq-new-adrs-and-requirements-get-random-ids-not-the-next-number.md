# ADR-4gnq: New ADRs and requirements get random IDs, not the next number

- **Status:** Accepted
- **Date:** 2026-12-12
- **Requirements:** QUAL-008

## Context

`docs.mjs new` gave a new ADR or requirement the highest number on `origin/main` or in the tree,
plus one (ADR-0061). Every branch counts on its own, so branches that run at the same time take
the same number. Main took 36 ADRs in three days, from many sessions at once, and two numbers
clashed on main within hours: ADR-0080 twice, then ADR-0083 three times (renumbered to 0083 to 0085 by hand). Each pull request
passed its checks against its own base, both merged, and main's `docs` job and
`DocumentationTests` turned red for every open pull request until someone renumbered.
`docs.mjs renumber` (ADR-0071) fixes a clash once it is seen, but someone has to see it, run it,
push and wait for CI again, and a clash that lands on main has to be untangled by hand: which
`ADR-0083` a file means depends on which pull request wrote it.

## Decision

This supersedes ADR-0061's "`new` takes the next number" and ADR-0071's `renumber`, which moved
a branch's numbers after main's. Everything else in both stands.

- **A new ADR or requirement gets a random ID**: four characters from `23456789bcdfghjkmnpqrstvwxyz`
  with at least one digit and one letter, for example `ADR-k7q2` or `REQ-m4x9`. No 0, 1 or l, which
  look alike, and no vowels, so an ID never spells a word. `node tools/docs/docs.mjs new adr|req
  "Title"` picks it with `crypto.randomInt` and checks it against the working tree and `origin/main`.
  There are about 450,000 such IDs; two branches that pick the same one at the same time are
  practically impossible.
- **The numbers already handed out stay**: ADR-0001 to ADR-0085 and REQ-001 to REQ-040 keep their
  files and every reference to them. Files are named `k7q2-title.md` and `REQ-m4x9-title.md`, as
  before with the number.
- **Numbers end there.** `docs.mjs check` and `DocumentationTests` fail on an ADR numbered above
  0085 or a requirement above 040 (a branch made with the old tool) and on any ID that is neither an
  old number nor a random ID. `docs.mjs renumber` now gives a branch's own numbered files, and any
  of its files whose ID main already has, fresh random IDs, and rewrites their references in the
  files the branch changed.
- **Order** in the generated indexes: the old numbers first, then random IDs by their ADR's date.

## Alternatives

- **Keep numbers and guard main** with a merge queue or "branch must be up to date": main would
  stay green, but the later pull request still fails, renumbers and waits for CI again, and with
  many sessions at once that is most pull requests.
- **Slugs as IDs** (`ADR-run-progress-lives-in-memory`): unique without a tool, but long in the
  code comments and Gherkin tags that cite them.
- **Dates** (`ADR-20261212-1`): branches on the same day still clash.
- **A workflow that numbers on merge**: rejected in ADR-0071, a bot that pushes to main or to
  people's branches is a second write path.
- **Renumber every old ADR and requirement**: about 1,100 references in 184 files, for no gain.

## Consequences

- No pull request has to renumber because another one merged first, and main no longer goes red
  for it.
- An ID no longer tells the order: the generated indexes and the ADR's date do. On GitHub the
  file list of `docs/adr/` shows the old numbers in order, then the random IDs.
- Branches opened before this change that added `ADR-0086` or `REQ-041` fail `check`
  with a message that says to run `node tools/docs/docs.mjs renumber`.
- `tools/docs/docs.mjs` and `DocumentationTests` both hold the last numbers (85, 40) and the
  alphabet; they change together.
