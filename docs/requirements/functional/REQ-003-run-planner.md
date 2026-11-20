## REQ-003: Run planner

- **Status:** Proposed
- **Milestone:** 6
- **Rationale:** Developers decide in the evening what the factory works on overnight.

### User story

As a developer, I want to plan runs for approved specs, so that the factory works on them tonight or now.

### Acceptance criteria

1. The user selects approved specs, a run type, one or more prompt versions and an executor, and schedules for tonight or starts now.
2. A/B: the same ticket with two prompt versions becomes two runs that are compared in the morning report.
3. The planner shows the expected budget against the nightly limit from `factory/budgets.yaml`.
4. Only tickets with an approved refinement can be planned.

### Out of scope

- Planning runs for tickets without an approved spec.

### Open questions

- None.
