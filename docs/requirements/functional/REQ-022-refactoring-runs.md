## REQ-022: Refactoring runs

- **Status:** Implemented
- **Milestone:** Workshop 2026
- **Rationale:** Every workshop team takes one refactoring through all stations; a refactoring is judged by behaviour that did not change (ADR-0023).
- **Gherkin:** `Acceptance/Features/RefactoringRun.feature`
- **Tests:** `Verification/GitVerifierTests` (ACME-105), `Runs/PatchGuardTests` (ACME-105), `Configuration/FactoryConfigLoaderTests`
- **Implementation:** `factory/run-types.yaml` (`refactor`), `factory/prompts/refactor/v1.md`, `Factory.Connectors/Fakes/DemoData.cs` (ACME-105), `Factory.Executors/Fake/DemoRefinementAgent.cs`, `Factory.Executors/Fake/FakeExecutor.cs`, `Factory.Executors/Fake/Patches/ACME-105.diff`, `Factory.Executors/Verification/StepBindings.cs`, `samples/demo-repo/src/Acme.Thermostat/HeatingSchedule.cs`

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

### Out of scope

- Proving equivalence beyond tests (mutation testing stays an extension point, REQ-013).

### Open questions

- None.
