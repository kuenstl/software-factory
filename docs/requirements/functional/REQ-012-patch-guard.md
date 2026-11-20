## REQ-012: Patch guard

- **Status:** Proposed
- **Milestone:** 6
- **Rationale:** Agents must not weaken the safety net they are measured by.

### User story

As a team, I want every patch checked before it is pushed, so that agents cannot change protected files or weaken tests unnoticed.

### Acceptance criteria

1. The guard rejects or flags a patch that touches protected paths (`.teamcity/`, CI config, `AGENTS.md`, `factory/`, skills) unless the run type allows it.
2. It rejects or flags a patch that deletes tests, removes assertions, adds skip or ignore attributes, or weakens existing tests.
3. It rejects or flags a patch that exceeds the run type's size limit.
4. Rejections appear in the morning report with the reason.

### Out of scope

- Rewriting patches.

### Open questions

- Which findings reject and which only flag — decide per rule in milestone 6.
