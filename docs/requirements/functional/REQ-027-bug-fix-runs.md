## REQ-027: Bug-fix runs

- **Status:** Implemented
- **Milestone:** Workshop 2026
- **Rationale:** A bug fix is only a fix when the bug was there before and is gone after. The factory must prove both on its own, not take the agent's word for it (ADR-0031).
- **Gherkin:** `Acceptance/Features/BugFixRun.feature`
- **Tests:** `Verification/GitVerifierTests` (fail-to-pass, unbound steps), `Runs/NightRunnerTests` (`FailToPassProblem`, pairing by position), `Configuration/FactoryConfigLoaderTests` (`verifyFailToPass`), `Executors/FakeExecutorTests`
- **Implementation:** `Factory.Core/Verification/Verification.cs`, `Factory.Executors/Verification/GitVerifier.cs`, `Factory.Executors/Verification/StepBindings.cs`, `Factory.Executors/Verification/StepBindingScenarioRunner.cs` (`Ran`), `Factory.Web/Hosting/NightRunner.cs` (`FailToPassProblem`), `Factory.Executors/Fake/Patches/ACME-107.diff`, `factory/prompts/fix-bug/`, `factory/skills/reproduce-bug.md`

### User story

As a team, I want a run type for bugs that reproduces the bug with a test before it fixes it, and a verification that checks the bug was there and is gone, so that the factory's bug fixes can be trusted like its features.

### Acceptance criteria

1. `factory/run-types.yaml` has a `fix-bug` run type with a prompt `prompts/fix-bug/v1.md` and the skill `skills/reproduce-bug.md`. Its definition of done: a new test reproduces the bug (fails without the fix, passes with it), the run report names the cause and the reproducing test, no existing test is weakened, only the files the fix needs change.
2. A run type may set `verifyFailToPass: true` (default `false`). A run type at autonomy `report` that sets it is a configuration problem: nothing is verified there.
3. With `verifyFailToPass`, verification runs the ticket's hidden scenarios on the clean checkout of the base commit before the patch is applied, then applies the patch and runs the test command and the hidden scenarios as usual (REQ-013). The checkout is cleaned between the two runs.
4. The hidden scenarios that run and fail on the base commit reproduce the bug; their number is stored with the run (`ScenariosReproducing`). A scenario that could not run there reproduces nothing: a step without a binding, hidden scenarios that do not build, or no result.
5. When no hidden scenario reproduces the bug, the run is `Failed` with category `spec` ("the bug is not reproduced"), and nothing is pushed. The reason names how many scenarios could not run on the base commit, and why.
6. When a reproducing scenario does not pass with the patch, the run is `Failed` with category `prompt` ("the bug is not fixed"), and nothing is pushed. The outcomes on the base commit and with the patch are paired by position, because two scenarios may have the same title.
7. Otherwise the run is published like any `pull-request` run (REQ-005); the pull request description reports how many hidden scenarios failed on the base commit and pass with the patch.
8. The demo Jira has the bug ACME-107 (the energy screen shows NaN before any heating hours are recorded, a real bug in `samples/demo-repo` the tech-debt scan of ACME-106 finds). Its demo refinement proposes hidden scenarios of which two fail on the base commit; the demo step bindings cover the usage statistics. The FakeExecutor's canned patch for ACME-107 adds the reproducing tests and the fix.

### Out of scope

- Running the agent's own new tests on the base commit: the hidden scenarios are the check the agent cannot see or change (QUAL-002).
- Reproducing UI bugs with screenshots or computer use.

### Open questions

- None.
