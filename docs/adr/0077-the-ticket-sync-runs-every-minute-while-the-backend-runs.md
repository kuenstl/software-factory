# ADR-0077: The ticket sync runs every minute while the backend runs

- **Status:** Accepted
- **Date:** 2026-12-12
- **Requirements:** REQ-031, REQ-039

## Context

The factory synced the tickets from Jira or GitHub Issues only when the backend started
(REQ-031 AC5). An issue created in the tracker afterwards did not show up until the backend was
restarted, so the getting-started guide had to tell people to quit the app and start it again
after creating an issue. REQ-031 listed "syncing tickets again while the backend runs" as out of
scope.

## Decision

- **A background service, `TicketSyncLoop`, runs the same sync every `Factory:TicketSyncInterval`**
  (1 minute by default; zero turns it off). It is the night scheduler's pattern (REQ-004):
  a `PeriodicTimer` on the injected `TimeProvider`, a `TickAsync` the tests call by hand.
- **Each sync waits at most `Factory:StartupSyncTimeout`**, as at start, and a failure is handled
  as at start: the snapshots stay and the health page shows why (REQ-031 AC5).
- **A sync writes only what changed.** A ticket whose fields are the tracker's already is not
  saved again, so an unchanged tracker neither reloads the open pages (REQ-030) nor adds an audit
  entry every minute. The sync at start still records its audit entry, as before.
- **One sync at a time:** the start and the loop share a lock in `TicketSync`.

## Alternatives

- **Webhooks from Jira or GitHub.** Instant, but the factory runs on a laptop or behind a company
  network that the tracker cannot reach, and each tracker needs its own registration and secret.
- **A "Sync now" button only.** People would still have to know to press it; the loop needs no
  extra step. A button can still be added later.
- **A shorter interval.** One list call a minute is well within GitHub's and Jira's rate limits;
  a few seconds would not be.

## Consequences

- A new or changed issue shows up within a minute without a restart; a deleted one leaves the list
  in the same way (ADR-0075).
- The tracker gets one list call per minute while the backend runs, also in the night.
- The health page's "last sync" time now moves every minute.
