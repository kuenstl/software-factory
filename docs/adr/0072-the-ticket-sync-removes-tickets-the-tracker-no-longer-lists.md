# ADR-0072: The ticket sync removes tickets the tracker no longer lists

- **Status:** Accepted
- **Date:** 2026-12-12
- **Requirements:** REQ-039, REQ-001

## Context

The ticket sync only added and updated snapshots; it never removed one the tracker did not list.
So a real-mode database that ran the demo before ADR-0064 kept the demo's tickets (ACME-101 …), and
a factory switched from Jira to GitHub Issues kept the Jira tickets. They were listed beside the
tracker's own tickets and could be refined, but approving wrote to the tracker for a key it does not
have and failed with "Issue ACME-101 does not exist".

## Decision

- A sync that succeeds removes every ticket snapshot whose key the tracker's project did not list.
  The tracker is the source of truth (REQ-001 AC2); a snapshot is only a copy.
- A sync that fails changes no snapshot (REQ-031 AC5, unchanged).
- Refinements, plans, runs and audit entries name a ticket by its key and are kept.

## Alternatives

- Mark the snapshot as gone and hide it: a new column and a migration for rows nothing can write to.
- Check the key against the tracker only on approval: the ticket would still be listed and refined first.
- Tell users to delete `factory.db` (ADR-0064's advice): it loses the real history too, and does not
  cover a change of tracker.

## Consequences

- The list shows only the tracker's tickets after every good sync, whatever the database held before.
- A ticket deleted or moved in the tracker leaves the list at the next sync; its refinements and runs
  stay in the history but cannot be opened from the ticket list. A queued run for it fails at start.
- In demo mode a new-feature issue created in the in-memory tracker leaves the list when the backend
  restarts, as the fake starts again from the demo data.
