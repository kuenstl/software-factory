## REQ-bzw6: Runs that change the same files wait for each other

- **Status:** Implemented
- **Milestone:** Workshop 2026
- **Rationale:** Two runs whose plans change the same file branch from the same main, and the second pull request conflicts. Every approved plan names its files (REQ-034 AC2), so the scheduler can keep such runs apart before they start (ADR-c4wf; workshop slide "Schedule runs by the files they touch").
- **Gherkin:** `Acceptance/Features/FileLanes.feature`
- **Tests:** `Runs/FileLanesTests`, `Configuration/FactoryConfigLoaderTests` (the switch)
- **Implementation:** `Factory.Core/Runs/FileLanes.cs`, `Factory.Web/Hosting/NightRunner.cs` (`TickAsync`), `Factory.Web/Hosting/RunWaits.cs`, `Factory.Web/Api/ApiContracts.cs` (`RunDetailDto.Waits`), `Factory.Connectors/Fakes/InMemoryBitbucket.cs` (`SetState`), `ui/src/routes/implementation/[id]/+page.svelte`

### User story

As a team, I want a run to wait while another ticket's run that changes the same files is going or waiting for review, so that the factory does not open two pull requests that conflict with each other.

### Acceptance criteria

1. A planned run waits while another ticket's run, whose approved plan names a file this run's approved plan also names, is running.
2. It also waits while such a run has an open factory pull request; once that pull request is merged or declined, the run starts at the next tick with a free slot.
3. It also waits while such a run was planned before it and is waiting itself, so runs that share files start in the order they were planned.
4. Runs of the same ticket never wait for each other (an A/B experiment group, REQ-003 AC2). Review fix runs (REQ-nj7d) and runs without a plan (report runs, REQ-024) never wait and hold no file back.
5. A run that shares no file starts at the first tick with a free slot, also when a run planned before it waits (REQ-004 AC4, AC5).
6. The run's page says, while it waits, which run it waits for, why (running, its open pull request with its number, or planned before it) and one file both plans name. `GET /api/runs/{id}` gives it as `waits` (REQ-019).
7. The rule is on when `factory/budgets.yaml` sets `night.waitForSharedFiles: true`; without it every run starts at the first tick with a free slot, as before (REQ-004 AC4). The demo configuration leaves it off, because the demo night runs ACME-101 and ACME-102, which both change `Thermostat.cs`, side by side on purpose.

### Business rules

- Paths are compared exactly, after removing a leading `./` and turning `\` into `/`.
- When the open pull requests cannot be listed, the tick leaves them out and logs it (ADR-c4wf).
- Why a run waits is worked out again at every tick and kept in memory; after a restart the first tick says it again.

### Out of scope

- Starting a waiting run anyway: the team merges or declines the pull request, or cancels the run.
- Waves planned ahead (contracts first) and rebasing a branch after another merged.

### Open questions

- None.
