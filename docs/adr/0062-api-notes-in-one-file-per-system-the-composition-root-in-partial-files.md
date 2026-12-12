# ADR-0062: API notes in one file per system, the composition root in partial files

- **Status:** Accepted; the CI change filter is superseded by ADR-0066
- **Date:** 2026-12-11
- **Requirements:** QUAL-008, QUAL-009

## Context

After ADR-0061 removed the index tables as a conflict source, two shared files still collided
most often. `docs/api-notes.md` (504 lines, one section per system) was extended by almost every
connector or executor change, always by appending. `FactoryServiceCollectionExtensions.cs`
(372 lines) wired the night, the agents and every external system in two long methods, so a
change for one system touched the same lines as a change for another.

## Decision

- `docs/api-notes/` holds one file per system or package, with its own sources table.
  `docs/api-notes.md` keeps the introduction and a list generated from the files' headings
  (`node tools/docs/docs.mjs generate`, as in ADR-0061). A new API gets a new file.
- `FactoryServiceCollectionExtensions` becomes a `partial` class with the same public methods
  and the same registrations in the same order. The main file keeps the entry points
  (`AddFactoryCore`, `AddFactoryDemo`, `AddFactoryProduction`, `AddDemoSignIn`); the night, the
  agent executors, the build-agent executor and each external system (Jira, GitHub, Bitbucket,
  TeamCity) have their own `FactoryServiceCollectionExtensions.<Part>.cs`. `AddFactoryConnectors`
  only chooses between the systems. A new system adds a file and one line there.
- CI: a `changes` job compares the pull request with its base. When only `docs/adr/` and the generated decision log changed, the build, UI and desktop jobs are skipped (a skipped job counts as passed for required checks); a `docs` job with the index check always runs.
- Code comments that pointed at `docs/api-notes.md` point at the file of their system.

## Alternatives

- **Separate static classes per part:** more names to learn; the partial class keeps one place
  to read ("read this file to see what runs") and the public API unchanged.
- **Assembly scanning or modules that register themselves:** the clever abstraction AGENTS.md
  rule 7 rules out.
- **`merge=union` on `api-notes.md` only:** appended sections survive, but edits to the same
  section would be duplicated silently.

## Consequences

A change for one system edits that system's notes file and its composition file. The order of
registrations is unchanged, which matters for `TryAdd` and `Replace` (the source mirror, the
secret provider). The remaining shared hot spots are `ApiContracts.cs`, `ui/src/lib/types.ts`,
the QUAL rows and the EF model snapshot.
