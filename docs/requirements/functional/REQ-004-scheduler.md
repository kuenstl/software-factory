## REQ-004: Scheduler

- **Status:** Proposed
- **Milestone:** 6
- **Rationale:** Runs must start unattended and stay within limits.

### User story

As a team, I want planned runs to start by themselves in the night window, so that results are ready in the morning.

### Acceptance criteria

1. A background service starts planned runs in the configured night window.
2. It respects the maximum number of parallel runs and the budgets (max runs per night, token or premium-request budget per run, timeout).
3. Every start, finish and failure is recorded (run history and audit log).

### Out of scope

- Starting runs outside the window except "start now".

### Open questions

- None.
