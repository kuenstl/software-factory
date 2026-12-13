## REQ-013: Verification with hidden scenarios

- **Status:** Implemented
- **Milestone:** 6
- **Rationale:** Results must be measured against criteria the agent never saw.
- **Gherkin:** `Acceptance/Features/DemoNight.feature`
- **Tests:** `Verification/GitVerifierTests`, `Verification/ReqnrollScenarioRunnerTests` (AC5, AC8), `Executors/TestCommandTests`, `Web/ScenarioRunnerWiringTests` (AC5)
- **Implementation:** `Factory.Core/Verification/*`, `Factory.Executors/Verification/*` (`ReqnrollScenarioRunner.cs`), `Factory.Web/Hosting/FactoryServiceCollectionExtensions.Night.cs`, `Factory.Web/Hosting/DemoSourceMirror.cs`, `samples/demo-repo/tests/Acme.Thermostat.Tests/Steps/`

### User story

As a team, I want each run verified on a clean checkout including hidden scenarios, so that scores are honest.

### Acceptance criteria

1. After a run the orchestrator applies the patch to a clean checkout and runs the test command.
2. It runs the hidden scenarios of the ticket and stores the scenario score (passed / total) per run.
3. Mutation testing on changed code is an extension point (`IMutationTester`); REQ-bgg8 runs Stryker.NET through it.
4. Verification clones the source repository at the run's base commit into a fresh checkout, applies the patch with `git apply`, runs the test command and records passed and failed tests. A test command that exits with an error counts at least one failed test, whatever its output's summary lines say.
5. Hidden scenarios are run by a scenario runner for the repository (ADR-0085). By default it runs them through the repository's own Reqnroll step definitions: each hidden feature, tagged `@factory-hidden`, is written into the test project `Factory:Scenarios:Project` and run with `dotnet test`; a step without a step definition fails its scenario as unbound ("No binding for the step: …"). The runner reads `Scenario`/`Example`, `Scenario Outline`/`Scenario Template` with `Examples` tables (one scenario per row), and `Background` steps of the feature or of the current `Rule`. `Factory:Scenarios:Runner=StepBindings` keeps the earlier runner with the demo bindings compiled into the factory.
6. A patch that does not apply fails verification; the run is Failed with category infrastructure.
7. Mutation testing: `IMutationTester`; `NoMutationTesting` reports "not run" (REQ-bgg8 for the run types that ask for it).
8. The hidden scenarios are graded by the step definitions of the base commit (ADR-0085): before they run, the folder `Factory:Scenarios:Steps` is put back to the checkout's `HEAD`, and step definitions the patch changed or added there are not used. The demo repository has Reqnroll in its existing test project and the demo steps in `tests/Acme.Thermostat.Tests/Steps/`.

9. Step definitions the factory wrote for the draft, and its generated test project, are written into the checkout after the step definitions are put back to the base commit, over anything the patch put there (REQ-qj87, ADR-phw6). A run with hidden scenarios of which none ran after the patch fails with "No hidden scenario ran".

### Business rules

- Verification runs the agent's code on the orchestrator (RISK-004). Its processes get the orchestrator's environment without secrets (QUAL-001, ADR-0017).

### Out of scope

- Mutation testing itself: REQ-bgg8.

### Open questions

- None. Step definitions for a customer repository live in that repository (ADR-0085), and the factory writes the missing ones and adds them with its pull request (ADR-phw6); `docs/reqnroll-scenarios.md` shows how to add Reqnroll to an existing test project.
