# ADR-tr8j: Desktop app adds missing factory files to the user's copy

- **Status:** Accepted
- **Date:** 2026-12-12
- **Requirements:** REQ-017, REQ-010

## Context

ADR-0038 copies the bundled `factory/` into the data folder once and never again. A release
that adds a required file (`refinement/steps.md`, REQ-qj87) left existing installs with the
Factory configuration page showing "required file is missing".

## Decision

On every backend start the app copies each bundled file the user's copy lacks. A file that
exists is never overwritten, so edits stay. This refines the "copied once" part of ADR-0038.

## Alternatives

- Overwrite changed files: loses the team's edits.
- Make the loader tolerate a missing file: hides a real configuration error.

## Consequences

New default files arrive with an update. A file the user deleted on purpose comes back.
