## REQ-009: Audit log

- **Status:** Implemented
- **Milestone:** 9
- **Rationale:** Every action with an effect outside the factory must be accountable.

### User story

As an operator, I want to see who started, approved or posted what and when, so that every outbound effect is accountable.

### Acceptance criteria

1. Every start, approval and post, and every outbound write (Jira comment, branch push, pull request, Bitbucket comment), is recorded with actor, action, target and time.
2. The audit log page lists the entries, newest first, to authenticated users.
3. The page shows the latest 500 entries and filters them by any text in actor, action, target or details.

### Out of scope

- Editing or deleting entries.

### Open questions

- None.
