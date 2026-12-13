## REQ-022: Refactoring runs

- **Status:** Implemented
- **Milestone:** Workshop 2026
- **Rationale:** Every workshop team takes one refactoring through all stations; a refactoring is judged by behaviour that did not change (ADR-0023).
- **Gherkin:** `Acceptance/Features/RefactoringRun.feature`
- **Tests:** `Verification/GitVerifierTests` (ACME-105, pass-to-pass), `Runs/PatchGuardTests` (ACME-105), `Runs/UnifiedDiffTests` (`TestFiles`), `Runs/NightRunnerTests` (`PassToPassProblem`), `Configuration/FactoryConfigLoaderTests` (`verifyPassToPass`)
- **Implementation:** `factory/run-types.yaml` (`refactor`), `factory/prompts/refactor/v1.md`, `factory/skills/characterisation-tests.md`, `Factory.Core/Verification/Verification.cs`, `Factory.Core/Guard/UnifiedDiff.cs` (`TestFiles`), `Factory.Executors/Verification/GitVerifier.cs`, `Factory.Web/Hosting/NightRunner.cs` (`PassToPassProblem`), `Factory.Connectors/Fakes/DemoData.cs` (ACME-105), `Factory.Executors/Fake/DemoRefinementAgent.cs`, `Factory.Executors/Fake/FakeExecutor.cs`, `Factory.Executors/Fake/Patches/ACME-105.diff`, `Factory.Executors/Verification/StepBindings.cs`, `samples/demo-repo/src/Acme.Thermostat/HeatingSchedule.cs`

### User story

As a team, I want a run type for refactorings that pins today's behaviour before the code changes, so that the factory can restructure code we do not dare to touch.

### Acceptance criteria

1. `factory/run-types.yaml` has a `refactor` run type with a prompt `prompts/refactor/v1.md`. Its definition of done: behaviour unchanged, existing tests unchanged, characterisation tests before restructuring, public API kept.
2. The refactor prompt tells the agent to add characterisation tests for untested code first, run them on the unchanged code, then restructure in small steps, and to report a bug a characterisation test shows instead of fixing it.
3. The patch guard applies to refactorings as to every run: deleted tests, removed assertions and skips are rejected (REQ-012).
4. The demo repository has `HeatingSchedule`, a class without tests built from nested conditions, and the demo Jira has the refactoring ticket ACME-105 for it.
5. The demo refinement of ACME-105 proposes hidden scenarios that describe today's behaviour of the schedule; they pass before and after the refactoring. The demo step bindings cover the schedule.
6. The FakeExecutor's canned patch for ACME-105 adds characterisation tests and replaces the conditions with a table of periods; it passes the tests, the guard and every hidden scenario.
7. The FakeExecutor's run report names the files its patch changes.
8. A run type may set `verifyPassToPass: true` (default `false`); `refactor` sets it. A run type that sets both `verifyPassToPass` and `verifyFailToPass`, or sets it at autonomy `report`, is a configuration problem (ADR-yg8h).
9. With `verifyPassToPass`, verification runs the ticket's hidden scenarios on the clean checkout of the base commit before the patch is applied, as for fail-to-pass (REQ-027 AC3). A hidden scenario that does not pass there, or cannot run there, does not describe today's behaviour: the run is `Failed` with category `spec`, and nothing is pushed.
10. With `verifyPassToPass`, verification also applies only the patch's test files (`PatchGuard.IsTestFile`) to the base commit and runs the test command there, so the agent's characterisation tests run against the unchanged code. When they fail there, they do not pin today's behaviour: the run is `Failed` with category `prompt`, and nothing is pushed. A patch that changes no test file skips this step. The checkout is cleaned before the whole patch is applied.
11. A hidden scenario that passes on the base commit and not with the patch means the behaviour changed: the run is `Failed` with category `prompt`, and nothing is pushed. Outcomes are paired by position, as in REQ-027 AC6. Otherwise the pull request description reports the pass-to-pass check: how many hidden scenarios and how many tests passed on the base commit and pass with the patch.

### Out of scope

- Proving equivalence beyond tests (mutation testing measures the tests, it proves no equivalence; REQ-bgg8).
- A snapshot or approval-testing library: characterisation tests are plain tests; the factory itself runs them before and after (ADR-yg8h).

### Open questions

- None.
