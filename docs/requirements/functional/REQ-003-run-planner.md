## REQ-003: Starting runs

- **Status:** Implemented
- **Milestone:** 6
- **Rationale:** Developers decide what the factory works on; an approved plan starts at once (ADR-0039).

### User story

As a developer, I want to start runs for approved plans, so that the factory works on them now.

### Acceptance criteria

1. The user selects tickets with an approved plan (REQ-034), a run type, one or more prompt versions and an executor, and starts the runs. Runs start as soon as a slot is free; there is no schedule to choose (ADR-0039).
2. A/B: the same ticket with two prompt versions becomes two runs that are compared in the morning report.
3. The page shows the expected budget against the nightly limit from `factory/budgets.yaml`.
4. Only tickets with an approved plan can be started, except for run types at autonomy `report` (REQ-024 AC4). A run records the approved plan it was started with.
5. A run counts toward the night it is started in: the window from `budgets.yaml` that is running, or the next one. The night names its morning report and holds the limit `maxRunsPerNight`.
6. Starting is refused, with the reason, when a ticket has no approved plan, a prompt version does not exist for the run type, the executor is not configured, the night would exceed `maxRunsPerNight`, or a ticket or prompt version is chosen more than once. Runs are started one request at a time, so two people starting at once cannot pass the limit together (ADR-0018).
7. The page shows, for the current night, how many runs are planned against `maxRunsPerNight` and the sum of the planned runs' token budgets.
8. Each run records the commit of `factory/` it was started with; the bundle is built when the run starts (REQ-011).
9. Starting a run is recorded in the audit log.

### Business rules

- Two or more prompt versions for one ticket form one experiment group (`ab-<ticket>-<first run id>`).
- A night is identified by the date its window starts; a run at 02:00 belongs to the previous date's night. For a window that does not cross midnight (e.g. 01:00–05:00), "tonight" after the window's end is the next date's window.

### Out of scope

- Starting runs for tickets without an approved plan, except report-level runs (REQ-024).
- Scheduling a run for later; every run starts now (ADR-0039).

### Open questions

- None.
