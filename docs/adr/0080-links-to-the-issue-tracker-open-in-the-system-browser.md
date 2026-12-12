# ADR-0080: Links to the issue tracker open in the system browser

- **Status:** Accepted
- **Date:** 2026-12-12
- **Requirements:** REQ-002, REQ-017, REQ-039

## Context

After a refinement was approved, the page named the issue it wrote to but did not link to it in
Jira or on GitHub, and offered no way on to the next step, the plan (REQ-034). The only link was
to the refinement page itself. The UI had no link to another site at all, so neither the API nor
the desktop app knew how to build or open one: a plain link inside the desktop app's window would
have replaced the factory's UI (and dropped its token) with the tracker's page.

## Decision

- **The backend builds the issue's page address**, since only it knows the tracker's address:
  `IssueLinks` (in `Factory.Web/Hosting`) answers Jira's `<base URL>/browse/<key>` or the GitHub
  issue's `<GitUrl>/<owner>/<name>/issues/<number>`, and `null` in demo mode, whose in-memory
  tracker has no page. The ticket in the refinement and plan views carries it as `url`.
- **The UI links the key** in the page head and in the approval notice when `url` is set, with
  `target="_blank"` and `rel="noopener noreferrer"`, and adds **Plan it** to the notice.
- **The desktop app opens links to other sites in the system's browser** (`links.rs`): its window
  cancels a navigation or a new-window request whose http(s) host is neither a loopback or
  `localhost` address nor the team server's host, and hands the address to `xdg-open`, `open` or
  `explorer`. Only http(s) addresses are handed on.

## Alternatives

- **A `Ticket.Url` column filled by the sync.** Needs a migration and is empty until the next
  sync; the address follows from the settings, so it is computed when read.
- **A port method `IIssueTracker.WebUrl`.** Every fake and test double of the port would need it,
  though only the two real clients have an answer.
- **`tauri-plugin-opener`.** A new dependency with its own permissions for one call; the platform's
  own opener does the same.

## Consequences

- The approved spec leads to the issue in the tracker and to the plan in one click.
- Demo mode shows the key without a link.
- **UNVERIFIED:** the desktop app's handling in a running WebKitGTK or WebView2 window; it is
  compiled and its rule is unit-tested.
