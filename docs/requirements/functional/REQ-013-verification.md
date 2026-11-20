## REQ-013: Verification with hidden scenarios

- **Status:** Proposed
- **Milestone:** 6
- **Rationale:** Results must be measured against criteria the agent never saw.

### User story

As a team, I want each run verified on a clean checkout including hidden scenarios, so that scores are honest.

### Acceptance criteria

1. After a run the orchestrator applies the patch to a clean checkout and runs the test command.
2. It runs the hidden scenarios of the ticket and stores the scenario score (passed / total) per run.
3. Mutation testing on changed code is an extension point with an interface and a no-op implementation only.

### Out of scope

- Mutation testing beyond the interface.

### Open questions

- How hidden Gherkin scenarios are executed against an arbitrary customer repository (bindings) — decide in milestone 6.
