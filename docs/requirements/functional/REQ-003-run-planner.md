## REQ-003: Starting runs

- **Status:** Implemented
- **Milestone:** 6
- **Rationale:** Developers decide what the factory works on by approving a plan; the plan's run starts at once, with no form to fill in (ADR-0040, ADR-0051).
- **Gherkin:** `Acceptance/Features/DemoNight.feature`, `Acceptance/Features/RunStart.feature`
- **Tests:** `Runs/RunPlannerTests` (duplicates, no approved plan), `Runs/NightClockTests`, `Web/WebApiTests` (planner), `Web/WebApiNightTests` (run again); Playwright `ui/e2e/demo-day.spec.ts`
- **Implementation:** `Factory.Core/Runs/RunPlanner.cs`, `Factory.Core/Runs/NightClock.cs`, `Factory.Web/Hosting/RunPlanningService.cs`, `Factory.Web/Hosting/PlanApprovalService.cs`, `ui/src/routes/runs/*` (Prompt lab), `ui/src/lib/components/ReportRuns.svelte`, `ui/src/routes/implementation/[id]/+page.svelte` (Run again)

### User story

As a developer, I want approving a plan to start its run, with the run type that fits the ticket, so that the factory works on it now without me picking run types, prompt versions or executors.

### Acceptance criteria

1. Approving a plan (REQ-034 AC5) starts one run for it: the plan's run type (REQ-034 AC11), that run type's `defaultPromptVersion` and the first configured executor. The run starts as soon as a slot is free; there is no schedule to choose (ADR-0040, ADR-0051). A start that is refused (AC6) leaves the plan approved; the plan page shows the reason and a "Start run" button that tries again.
2. A/B: the Prompt lab page, linked from the metrics page, starts runs by hand for experiments: tickets with an approved plan, a run type and one or more prompt versions, the run type's default version marked. It offers no executor: the runs use the first configured executor, as approval does (AC1), so an A/B pair compares prompt versions and nothing else. Next to the start button the page says how many tickets and versions make how many runs. The same ticket with two prompt versions becomes two runs that are compared on the metrics page (REQ-035 AC6).
3. The page shows the expected budget against the nightly limit from `factory/budgets.yaml`.
4. Only tickets with an approved plan can be started, except for run types at autonomy `report` (REQ-024 AC4). A run records the approved plan it was started with.
5. A run counts toward the night it is started in: the window from `budgets.yaml` that is running, or the next one. The night holds the limit `maxRunsPerNight`.
6. Starting is refused, with the reason, when a ticket has no approved plan, a prompt version does not exist for the run type, the request names an executor that is not configured (a request that names none gets the first configured executor; with none configured it is refused), the night would exceed `maxRunsPerNight`, or a ticket or prompt version is chosen more than once. Runs are started one request at a time, so two people starting at once cannot pass the limit together (ADR-0018).
7. The page shows, for the current night, how many runs are planned against `maxRunsPerNight` and the sum of the planned runs' token budgets.
8. Each run records the commit of `factory/` it was started with; the bundle is built when the run starts (REQ-011).
9. Starting a run is recorded in the audit log.
10. A report run (autonomy `report`, REQ-024) starts with one button where its task lives: "Triage" on a ticket's refinement page (REQ-028), "Scan tech debt" and "Run retrospective" on the metrics page (REQ-025, REQ-029). The button uses the run type's default prompt version and the first configured executor. A run type that is not at autonomy `report` cannot be started this way.
11. A run that ended `Failed` or `Cancelled` (stopped by a person, or cut off when the factory shut down or crashed, REQ-004) can be run again with one button, "Run again", on its own page (REQ-006 AC9): a new run of the same ticket, run type, prompt version and executor, with the ticket's approved plan as it is now and a new bundle (REQ-011). It is started like any run (AC4, AC6, AC8, AC9) and the audit log records which run it repeats (`run.again`). It is refused, with the reason, when the run did not end `Failed` or `Cancelled`, or when a run of the same ticket and run type is still planned or running. The earlier run stays as it was; once started, the page opens the new run.

### Business rules

- Two or more prompt versions for one ticket form one experiment group (`ab-<ticket>-<first run id>`). A version started in the Prompt lab joins the ticket's earlier runs of the same run type and night that are in no group yet, such as the run its plan's approval started.
- "Run again" does not resume the earlier run: a run's bundle is built once (REQ-004 business rule), so the new run starts from the beginning. A branch or pull request the earlier run already published stays recorded on that run.
- A night is identified by the date its window starts; a run at 02:00 belongs to the previous date's night. For a window that does not cross midnight (e.g. 01:00–05:00), "tonight" after the window's end is the next date's window.

### Out of scope

- Starting runs for tickets without an approved plan, except report-level runs (REQ-024).
- Choosing the run type or prompt version on the way to an ordinary run; only the Prompt lab offers that. Choosing the executor of a run on any page.
- Scheduling a run for later; every run starts now (ADR-0040).

### Open questions

- None.
