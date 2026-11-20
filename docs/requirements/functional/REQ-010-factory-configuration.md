## REQ-010: Factory configuration

- **Status:** Proposed
- **Milestone:** 3
- **Rationale:** Participants change behaviour through versioned files, not code.

### User story

As a workshop participant, I want to change prompts, run types, risk zones and budgets in `factory/`, so that I can improve the factory without changing code.

### Acceptance criteria

1. The orchestrator loads and validates `factory/` (prompts, refinement, review, `risk-zones.yaml`, `run-types.yaml`, `budgets.yaml`) per run.
2. It stores the git commit of `factory/` with every run.
3. Prompt templates use placeholders (`{{ticket.key}}`, `{{spec}}`, `{{definitionOfDone}}`, `{{impactFiles}}`); each template states goal, constraints, definition of done and what to do when blocked (write an open question into the run report, do not guess).

### Out of scope

- A plugin system.

### Open questions

- None.
