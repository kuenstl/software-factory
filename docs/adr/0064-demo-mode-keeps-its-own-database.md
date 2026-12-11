# ADR-0064: Demo mode keeps its own database

- **Status:** Accepted
- **Date:** 2026-12-11
- **Requirements:** REQ-001, REQ-017

## Context

ADR-0004 put the whole store in one file, `<DataDirectory>/factory.db`, whatever the mode. With the
desktop app the same data folder first runs the demo and then, after the wizard's "Switch to real mode"
(REQ-017 AC5.4), real mode. The demo's tickets (ACME-101 …), runs, refinements and audit entries stayed
in that file, so real mode listed them beside the team's own tickets, and the ticket sync never removes
a ticket it did not get.

## Decision

- Demo mode keeps its database and its context bundles in `<DataDirectory>/demo`
  (`demo/factory.db`, `demo/bundles`); real mode keeps them where ADR-0004 put them.
  `FactoryServiceCollectionExtensions.WorkDirectory` is the one place that decides.
- Tokens (`secrets/`, `keys/`), `settings.json` and the source mirror stay in the data folder,
  shared by both modes: they are this machine's, not the demo's.
- This extends ADR-0004 for demo mode; its decision for real mode is unchanged.

## Alternatives

- Delete the demo's rows when real mode starts: the database cannot tell a demo ticket from a real
  one of a project that is also called ACME, and switching back would lose the demo.
- Move real mode to a new file: every server and desktop install that runs real mode today would
  start with an empty history.

## Consequences

- Switching between demo and real mode is safe both ways; each shows only its own data.
- A data folder that ran the demo before this change keeps the demo's rows in `factory.db`. If it is
  meant for real mode, delete that file once while the backend is stopped (the demo starts fresh in
  `demo/`).
- Tests and tools that looked for the demo database at `<DataDirectory>/factory.db` look in `demo/`.
