## REQ-013: Verification with hidden scenarios

- **Status:** Implemented
- **Milestone:** 6
- **Rationale:** Results must be measured against criteria the agent never saw.
- **Gherkin:** `Acceptance/Features/DemoNight.feature`
- **Tests:** `Verification/GitVerifierTests`, `Executors/TestCommandTests`
- **Implementation:** `Factory.Core/Verification/*`, `Factory.Executors/Verification/*`, `Factory.Web/Hosting/DemoSourceMirror.cs`

### User story

As a team, I want each run verified on a clean checkout including hidden scenarios, so that scores are honest.

### Acceptance criteria

1. After a run the orchestrator applies the patch to a clean checkout and runs the test command.
2. It runs the hidden scenarios of the ticket and stores the scenario score (passed / total) per run.
3. Mutation testing on changed code is an extension point with an interface and a no-op implementation only.
4. Verification clones the source repository at the run's base commit into a fresh checkout, applies the patch with `git apply`, runs the test command and records passed and failed tests. A test command that exits with an error counts at least one failed test, whatever its output's summary lines say.
5. Hidden scenarios are run by a scenario runner for the repository. The demo runner turns each scenario into an xUnit test through step bindings for the thermostat and runs it in the checkout; a step without a binding fails its scenario. The runner reads `Scenario`/`Example`, `Scenario Outline`/`Scenario Template` with `Examples` tables (one scenario per row), and `Background` steps of the feature or of the current `Rule`.
6. A patch that does not apply fails verification; the run is Failed with category infrastructure.
7. Mutation testing: `IMutationTester` with a no-op implementation that reports "not run".

### Business rules

- Verification runs the agent's code on the orchestrator (RISK-004). Its processes get the orchestrator's environment without secrets (QUAL-001, ADR-0017).

### Out of scope

- Mutation testing beyond the interface.

### Open questions

- Scenario bindings for a customer repository are written per repository; the demo bindings show the shape.
