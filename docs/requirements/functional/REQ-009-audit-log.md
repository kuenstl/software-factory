## REQ-009: Audit log

- **Status:** Implemented
- **Milestone:** 9
- **Rationale:** Every action with an effect outside the factory must be accountable.
- **Gherkin:** `Acceptance/Features/AuditLog.feature`, `Acceptance/Features/ServerHosting.feature` (the signed-in Windows user), `Acceptance/Features/DemoNight.feature` (push, pull request, Jira comment)
- **Tests:** `Persistence/EfAuditLogTests`, `Web/WebApiTests`, `Refinements/OutboundWriterTests` (the one audited write path)
- **Implementation:** `Factory.Persistence/EfAuditLog.cs`, `Factory.Core/Outbound/OutboundWriter.cs`, `Factory.Web/Api/FactoryEndpoints.cs` (`/api/audit`), `ui/src/routes/audit/*`, the layout tested by `ui/e2e/audit.spec.ts`

### User story

As an operator, I want to see who started, approved or posted what and when, so that every outbound effect is accountable.

### Acceptance criteria

1. Every start, approval and post, and every outbound write (Jira comment, branch push, pull request, Bitbucket comment), is recorded with actor, action, target and time.
2. The audit log page lists the entries, newest first, to authenticated users: the latest 200, and "Load older entries" adds the next 200 below them while there are older ones. The address keeps how far the list reaches (`/audit?from=<entry id>`), so a reload or a live update (REQ-030) keeps the older entries.
3. The audit log is never wider than its panel: at 1366 × 900 the page does not scroll sideways and every action stays on one line, its target beneath it; long details wrap (ADR-p4fh).

### Out of scope

- Editing or deleting entries.

### Open questions

- None.
