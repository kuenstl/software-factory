## REQ-bgg8: Mutation and property testing

- **Status:** Implemented
- **Milestone:** Workshop 2026
- **Rationale:** Passing tests and hidden scenarios say the change does what was asked; they do not say whether the agent's tests would notice if the code were wrong. Mutation testing measures that for the lines the agent changed. Property tests check a rule over many generated inputs instead of a few examples. The agent cannot add a package (no network, `Directory.Packages.props` and `dotnet-tools.json` are protected paths), so the factory runs Stryker.NET itself and the product repository carries FsCheck before a run starts (ADR-9x4h).
- **Gherkin:** `Acceptance/Features/MutationTesting.feature`
- **Tests:** `Verification/StrykerMutationTesterTests`, `Verification/MutationReportTests` (properties), `Verification/GitVerifierTests` (mutation), `Runs/NightRunnerTests` (mutation), `Configuration/FactoryConfigLoaderTests` (`mutationTesting`, `mutationThreshold`), `Web/MutationTesterWiringTests`, `Runs/UnifiedDiffPropertyTests`, `Runs/RunHistoryTests` (mutation), `Domain/RunResultPropertyTests`, `Verification/GitVerifierPropertyTests`, Vitest `ui/src/lib/format.test.ts` (`mutationScore`), demo repository `tests/Acme.Thermostat.Tests/ThermostatProperties.cs`
- **Implementation:** `Factory.Core/Verification/Verification.cs` (`MutationResult`, `IMutationTester`), `Factory.Core/Verification/MutationReport.cs`, `Factory.Core/Guard/UnifiedDiff.cs` (`SourceFiles`), `Factory.Executors/Verification/StrykerMutationTester.cs`, `Factory.Executors/Verification/GitVerifier.cs`, `Factory.Core/Configuration/*` (`mutationTesting`, `mutationThreshold`), `Factory.Core/FactoryMode.cs` (`MutationOptions`), `Factory.Core/Domain/RunResult.cs`, `Factory.Web/Hosting/NightRunner.cs`, `Factory.Web/Hosting/FactoryServiceCollectionExtensions.Night.cs`, `Factory.Web/Api/ApiContracts.cs`, `ui/src/lib/format.ts`, `ui/src/routes/implementation/[id]/+page.svelte`, `factory/run-types.yaml`, `factory/skills/property-tests.md`, `samples/demo-repo/.config/dotnet-tools.json`, `docs/mutation-and-property-testing.md`

### User story

As a team, I want the factory to measure how well an agent's tests catch mistakes in the code it changed, and I want agents to be able to write property tests, so that a green run means the tests are strong and not only that they pass.

### Acceptance criteria

1. A run type with `mutationTesting: true` has the changed code of a verified patch mutation-tested: after the test command and the hidden scenarios, verification runs Stryker.NET in the verification checkout, on the non-test `.cs` files the patch adds or changes (deleted files and test files, as the patch guard names them, are left out). Without changed source files mutation testing reports "not run: no source file changed"; when the test command failed, "not run: the tests failed".
2. Stryker runs in the folder `Factory:Mutation:Project` of the checkout (default `tests/Acme.Thermostat.Tests`) with the command `Factory:Mutation:Command` (default `dotnet stryker`), one `--mutate` per changed file as an absolute path, the JSON reporter, and at most `Factory:Mutation:Timeout` (default 20 minutes). When the checkout has a tool manifest (`.config/dotnet-tools.json`), `dotnet tool restore` runs first. `Factory:Mutation:Tester=Off` switches mutation testing off on this machine.
3. The factory reads Stryker's JSON report: mutants Killed or Timeout are detected, Survived or NoCoverage are not; other statuses (Ignored, CompileError, RuntimeError, Pending) do not count. The mutation score is detected out of detected plus undetected, as Stryker computes it.
4. Mutation testing never fails a run: when Stryker exits with an error, times out or writes no report, the run's mutation result says "not run" with the reason, and the run goes on as without it.
5. The run stores the mutants killed and counted and a summary that names up to 20 surviving mutants by file, line and mutator. The run report (REQ-005 AC6) has a line "Mutation testing: 10 of 12 mutants killed (83%)" or "Mutation testing: not run: …", and the run's page shows the score next to the hidden scenarios.
6. `mutationThreshold` (a percentage 1–100, only with `mutationTesting: true`) flags a run whose score is below it: the run keeps its status, its report and its page's checks say "Mutation score 45% is below the run type's threshold of 60%", and the run counts a problem on the Implementation page. A run whose mutation testing did not run is not flagged.
7. `mutationTesting` and `mutationThreshold` are validated with `run-types.yaml`; autonomy `report` cannot ask for mutation testing.
8. The demo repository carries FsCheck (`FsCheck.Xunit`) in its test project and `dotnet-stryker` in its tool manifest, so an agent can write property tests and the factory can mutation-test without adding a package. The skill `skills/property-tests.md` tells the agent when to write a property and that it may only use FsCheck when the test project already references it.
9. In tests and the UI's end-to-end tests the mutation tester is a fake or off, so no test needs Stryker or the network (QUAL-003).

### Out of scope

- Failing a run on its mutation score: the threshold flags, a person decides (ADR-9x4h).
- Mutating a test project, or a source project the configured test project does not reference: Stryker leaves files outside its project out.
- Adding FsCheck or Stryker to a customer repository: the team does it once (`docs/mutation-and-property-testing.md`).

### Open questions

- None.
