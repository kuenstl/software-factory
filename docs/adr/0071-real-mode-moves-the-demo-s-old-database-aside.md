# ADR-0071: Real mode moves the demo's old database aside

- **Status:** Accepted
- **Date:** 2026-12-12
- **Requirements:** REQ-001, REQ-017

## Context

ADR-0064 gave demo mode its own database in `<DataDirectory>/demo`, but left a data folder that ran
the demo before that change with the demo's tickets (ACME-101 …), runs, refinements and audit entries
in `<DataDirectory>/factory.db`, real mode's file. It asked the user to delete that file by hand. A
desktop install updated in place and then switched to real mode in the wizard still showed the demo's
tickets beside the team's own, and nothing told the user why or what to do.

## Decision

- Before real mode opens `<DataDirectory>/factory.db`, `LegacyDemoDatabase.MoveAside` checks whether
  the file holds every ticket of the demo (`DemoData.Issues`) with the demo's summary. If it does, it
  moves the file (with its `-wal` and `-shm` files) and `bundles/` into `demo/`: as `demo/factory.db`
  and `demo/bundles`, or, when the demo has its own database there already, with a
  `.before-<UTC time>` suffix. Real mode then starts with an empty database.
- The backend logs a warning and records `demo.data.moved` by `factory` in real mode's new audit log,
  naming where the file went.
- Nothing is deleted. The demo mode of the same folder shows the old demo again when it was moved to
  `demo/factory.db`.

## Alternatives

- Delete the demo's rows from the file: a file the demo and real mode both wrote before ADR-0064
  would lose real history mixed in with the demo's, and the audit log is append-only (REQ-009).
- Match the project key `ACME` only: a real project of that name would be moved. Requiring every
  demo ticket with its exact summary makes a false match practically impossible.
- Keep the manual step of ADR-0064: users do not read ADRs; the bug report shows they miss it.

## Consequences

- An install updated from before ADR-0064 shows only its own tickets in real mode, without a manual step.
- A file that held real-mode history beside the demo's (real mode used on that folder before ADR-0064)
  moves with the demo's rows; it is kept in `demo/` and the audit entry names it.
- The bundles move with the database, so run numbers counted from 1 in the new file do not meet old bundles.
