## REQ-qj87: Factory-owned step definitions

- **Status:** Implemented
- **Milestone:** 10
- **Rationale:** Hidden scenarios checked a run only where the product repository already had a Reqnroll step definition for every phrase (ADR-0085). A new feature brings new phrases ("Boost is pressed"), and a repository without Reqnroll has none: the scenarios checked nothing, and nobody noticed before the run. The factory writes the missing step definitions itself while the draft is refined, and the pull request carries them with the feature files, so the repository owns them afterwards (ADR-phw6).
- **Gherkin:** `Acceptance/Features/FactoryOwnedSteps.feature`
- **Tests:** `Refinements/ScenarioChecksTests` (AC6, AC7), `Refinements/StepRepairTests` (AC13, AC15), `Refinements/AcceptanceLayoutTests` (AC2, AC4, AC14), `Refinements/StepWriterTests` (AC1, AC15), `Refinements/AcceptanceSuitesTests` (AC9, AC10), `Verification/AcceptanceSuiteWriterTests` (AC2, AC3, AC6, AC8, AC14, AC16), `Verification/ReqnrollScenarioRunnerTests` (AC3, AC6, AC16), `Runs/PatchGuardTests` (AC9), `Connectors/GitCliPusherTests` (AC10), `Runs/NightRunnerTests` (AC11); Playwright `ui/e2e/refinement-chat.spec.ts` (AC5, AC12)
- **Implementation:** `Factory.Core/Refinement/IStepWriter.cs`, `Factory.Core/Refinement/ScenarioChecks.cs`, `Factory.Core/Verification/Verification.cs`, `Factory.Core/Refinement/AcceptanceSuites.cs`, `Factory.Core/Ports/FilesCommit.cs`, `Factory.Executors/Verification/AcceptanceSuiteWriter.cs`, `Factory.Executors/Copilot/CopilotStepWriter.cs`, `Factory.Executors/Fake/DemoStepWriter.cs`, `Factory.Web/Hosting/RefinementService.cs`, `Factory.Web/Hosting/NightRunner.cs`, `Factory.Connectors/Git/GitCliPusher.cs`, `factory/refinement/steps.md`, `ui/src/lib/components/RefinementChat.svelte`

### User story

As a developer, I want the factory to write the step definitions my hidden scenarios need and add them to the pull request with the feature files, so that every hidden scenario checks the run without me writing bindings first.

### Acceptance criteria

1. **Check against today's code writes the missing steps** (REQ-002 AC22): before it runs the hidden scenarios, the check asks a step writer for step definitions of every step of the hidden and the visible scenarios the repository cannot bind yet (the pull request adds both), unless step definitions written for the draft's current hidden scenarios are stored. The step writer reads the repository read-only, reuses the repository's own step definitions where they match, and gets the visible and hidden scenarios only as delimited data (QUAL-004). **Write again** asks it again.
2. **Where the steps go.** When `Factory:Scenarios:Project` references `Reqnroll`, the steps are one file `<Factory:Scenarios:Steps>/Generated/<Name>Steps.cs`. Otherwise the factory uses its own test project, `Factory:Scenarios:FactoryProject` (`tests/Acceptance` by default): a project of the repository with Reqnroll that an earlier pull request added, or, when there is none, a new one the factory generates (`Reqnroll.xUnit`, `xunit`, `xunit.runner.visualstudio`, `Microsoft.NET.Test.Sdk`, a reference to the product project the step writer names, its target framework), with the steps in its `Steps/Generated/` folder.
3. **The steps grade the run as written.** At the check and in verification the factory writes the stored steps (and the generated project) into the checkout after the step definitions are put back to the base commit (REQ-013 AC8), over anything the patch put at those paths.
4. **The code seam.** Steps for new behaviour call the smallest new code they need; the step writer lists its signatures. The spec gets a section "Code seam" with that list, and the agent receives it with the spec; the hidden examples stay hidden.
5. **The draft shows them.** The "Today's code" panel lists the generated step definitions (folded, read-only, highlighted), the code seam and the steps the writer could not bind with its reason, and offers **Write again**. Approving the draft approves them.
6. **A scenario that needs the seam.** When the hidden scenarios do not build on today's code only because code the seam names is missing, each scenario reads "fails today: needs the code seam". For a change of behaviour that counts as failing today, and in a bug-fix run's verification as failing on the base commit (it reproduces the bug, REQ-027); for a refactoring (REQ-022) a seam is a change of behaviour and the check "Every hidden scenario passes on today's code" is not met.
7. **Nothing checked blocks approval.** While a check is stored and no hidden scenario ran, failed for want of the seam or is unbound, the Definition of Ready asks "The hidden scenarios run on today's code" (not met).
8. The generated project turns off central package management for itself, so it builds in a repository that uses `Directory.Packages.props`.
9. **The agent does not grade itself.** A patch that changes a path of the stored steps or of the factory's generated project is rejected by the patch guard.
10. **The pull request carries the scenarios.** After verification, the run's branch gets a second commit, "Acceptance scenarios for <key>", that adds the visible and the hidden feature files (without the `@factory-hidden` tag; a hidden one goes to `Hidden/<rule>-hidden.feature`: a rule can have both, and the two name the same feature, so they need separate folders to build as separate Reqnroll classes) to `<project>/Features/<key>/`, the stored step definitions and the generated project when the factory made one. It goes through the one audited write path with the agent's commit (QUAL-006). The pull request's report says what the commit adds.
11. **A run that checked nothing fails.** When a run has hidden scenarios and none of them ran after the patch, the run fails with "No hidden scenario ran" (category missing tests) instead of succeeding.
12. **Where they run is visible.** The panel names the test project the steps run in and says when it is a project the factory adds with the pull request. (`setup check` cannot tell: it has no checkout of the repository.)
13. **Generated steps never fail on warnings.** The stored steps file starts with `#pragma warning disable` (added once, unless the writer put it there), so a repository that treats warnings as errors builds it.
14. **The seam covers its types.** A build counts as needing the code seam (AC6) also when an error is a missing constructor or overload (CS1729, CS1501, CS1503, CS7036) of a type the seam adds to, for example `Thermostat` for the seam `Thermostat(double target, TimeOnly until)` or `void Thermostat.Boost(TimeOnly at)`.
15. **The step writer repairs its steps.** When steps written by this check make no hidden scenario build on today's code for a reason other than the seam, the check gives the step writer its previous file, its seam and the compiler's errors, all as delimited data (QUAL-004), and runs the scenarios again; at most twice. The last steps and outcomes are stored, the panel says how often they were repaired, and the audit entry of the generated steps names the count. Steps stored by an earlier check are repaired only on **Write again**. Nobody refining the draft has to read code for this.
16. **The reason is readable.** A scenario whose scenarios did not build carries the distinct compiler errors ("the hidden scenarios did not build: CS1002: ; expected"), not the last lines of the build.

### Out of scope

- Adding the generated project to the repository's solution file; a person adds it after merging if the solution's test command should run it.
- Languages other than C# and test frameworks other than xUnit v2 for the generated project.

### Open questions

- None.
