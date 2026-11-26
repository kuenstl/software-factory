## REQ-004: Scheduler

- **Status:** Implemented
- **Milestone:** 6
- **Rationale:** Runs must start unattended and stay within limits.

### User story

As a team, I want planned runs to start by themselves in the night window, so that results are ready in the morning.

### Acceptance criteria

1. A background service starts planned runs in the configured night window.
2. It respects the maximum number of parallel runs and the budgets (max runs per night, token or premium-request budget per run, timeout).
3. Every start, finish and failure is recorded (run history and audit log).
4. A run planned for tonight starts only while the clock is inside the night window; a "start now" run starts at the next tick.
5. At most `maxParallelRuns` runs are running at once; runs start in the order they were planned. The scheduler does not wait for the runs it started: each tick fills the slots that are free, so a slot is used again as soon as its run ended (ADR-0018).
6. A run that throws is marked Failed with category infrastructure; the scheduler carries on with the next run.
7. Each run gets its own bundle, workspace and verification checkout under the data directory. The workspace and the verification checkout are removed when the run ends; the bundle and the results stay.
8. The executor's own limits decide first: the orchestrator stops an executor only after the run's timeout plus the executor's overhead (its test command, a build queue); the run then ends `TimedOut`.

### Business rules

- A run never stays Running. When the factory shuts down during a run, the run ends Cancelled (infrastructure). Runs still Running when the scheduler starts (after a crash) end Cancelled (infrastructure) too; they are not restarted, because a run's bundle is built once.
- A review that fails or times out after the pull request was opened is audited (`review.failed`) and does not change the run's result.

- The scheduler ticks every 30 seconds; tests drive it one tick at a time and wait for the runs it started. When the factory stops, it waits for the runs that are going to record that they were stopped.

### Out of scope

- Starting runs outside the window except "start now".

### Open questions

- None.
