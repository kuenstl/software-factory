## REQ-003: Run planner

- **Status:** Implemented
- **Milestone:** 6
- **Rationale:** Developers decide in the evening what the factory works on overnight.

### User story

As a developer, I want to plan runs for approved specs, so that the factory works on them tonight or now.

### Acceptance criteria

1. The user selects approved specs, a run type, one or more prompt versions and an executor, and schedules for tonight or starts now.
2. A/B: the same ticket with two prompt versions becomes two runs that are compared in the morning report.
3. The planner shows the expected budget against the nightly limit from `factory/budgets.yaml`.
4. Only tickets with an approved refinement can be planned, except for run types at autonomy `report` (REQ-024 AC4).
5. A plan names its night: tonight (the window from `budgets.yaml` that starts today) or "start now", which runs as soon as a slot is free and still counts toward tonight.
6. Planning is refused, with the reason, when a ticket has no approved refinement, a prompt version does not exist for the run type, the executor is not configured, the night would exceed `maxRunsPerNight`, a ticket or prompt version is chosen more than once, or the night (not "start now") is already over. Plans are made one at a time, so two people planning at once cannot pass the limit together (ADR-0018).
7. The planner shows, for the selected night, how many runs are planned against `maxRunsPerNight` and the sum of the planned runs' token budgets.
8. Each run records the commit of `factory/` it was planned with; the bundle is built when the run starts (REQ-011).
9. Planning is recorded in the audit log.

### Business rules

- Two or more prompt versions for one ticket form one experiment group (`ab-<ticket>-<first run id>`).
- A night is identified by the date its window starts; a run at 02:00 belongs to the previous date's night. For a window that does not cross midnight (e.g. 01:00–05:00), "tonight" after the window's end is the next date's window.

### Out of scope

- Planning runs for tickets without an approved spec, except report-level runs (REQ-024).

### Open questions

- None.
