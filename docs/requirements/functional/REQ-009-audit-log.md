## REQ-009: Audit log

- **Status:** Proposed
- **Milestone:** 9
- **Rationale:** Every action with an effect outside the factory must be accountable.
- **Gherkin:** —
- **Tests:** `Persistence/EfAuditLogTests` (log only)
- **Implementation:** `Factory.Persistence/EfAuditLog.cs`, `ui/src/routes/audit/*` (partial)

### User story

As an operator, I want to see who started, approved or posted what and when, so that every outbound effect is accountable.

### Acceptance criteria

1. Every start, approval and post, and every outbound write (Jira comment, branch push, pull request, Bitbucket comment), is recorded with actor, action, target and time.
2. The audit log page lists the entries, newest first, to authenticated users.

### Out of scope

- Editing or deleting entries.

### Open questions

- None.
