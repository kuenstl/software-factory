## REQ-002: Refinement chat

- **Status:** Proposed
- **Milestone:** 5
- **Rationale:** Tickets must become specs an agent can work from before a run is planned.

### User story

As a developer, I want an agent to grill me about a Jira ticket and draft a spec, hidden scenarios, impact files and sub-tasks, so that unattended runs start from an approved spec.

### Acceptance criteria

1. The user picks a Jira ticket; the agent first asks clarifying questions before it drafts anything (instructions in `factory/refinement/system.md`).
2. The agent then drafts a spec from `factory/refinement/spec-template.md`, hidden acceptance scenarios (one `.feature` file per rule), an impact file list and agent-sized sub-tasks.
3. The conversation steps (idea, why it matters, rules, Given/When/Then examples per rule, plan) are a small state machine; the agent fills each step.
4. The agent may read the repository with read-only tools for the impact analysis.
5. The user can edit the draft and approve it. The Definition of Ready must hold before approval.
6. On approval the spec and sub-tasks are written to Jira as a comment (and optionally as sub-tasks); the hidden scenarios are stored only in the orchestrator.

### Out of scope

- Writing hidden scenarios to Jira or into a bundle.

### Open questions

- What exactly the Definition of Ready contains for this team (agent-pipeline's DoR: description, at least one acceptance criterion, estimate) — confirm in milestone 5.
