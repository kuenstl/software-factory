using Factory.Core.Domain;
using Factory.Core.Refinement;
using Factory.Core.Verification;
using Factory.Executors.Fake;
using Factory.Executors.Verification;
using Factory.Tests.Support;

namespace Factory.Tests.Verification;

/// <summary>REQ-013: verification on a clean checkout with the demo bindings. Each test has its own repositories.</summary>
public sealed class GitVerifierTests : IAsyncLifetime
{
  private readonly TempDirectory _work = new();
  private DemoSourceRepository _source = null!;

  public async Task InitializeAsync() => _source = await DemoSourceRepository.CreateAsync();

  public async Task DisposeAsync()
  {
    await _source.DisposeAsync();
    _work.Dispose();
  }

  // The hidden scenarios the demo refinement agent proposes for ACME-101, ACME-102, ACME-105 and ACME-107.
  internal static IReadOnlyList<FeatureFile> Hidden(string ticket) => ticket == "ACME-107"
    ?
    [
      Feature("ACME-107", "An empty history averages to zero", "Given no heating hours are recorded, when the energy screen opens, then the average of the last week is 0 hours", "Given no heating hours are recorded, when the energy screen opens, then the average of the last month is 0 hours"),
      Feature("ACME-107", "Recorded days are averaged as before", "Given 4 hours are recorded on each of 3 days, when the energy screen opens, then the average of the last week is 4 hours"),
    ]
    : ticket == "ACME-105"
    ?
    [
      Feature("ACME-105", "Weekday periods stay the same", "Given a base target of 20 °C, when it is Monday 07:00, then the scheduled target is 20 °C", "Given a base target of 20 °C, when it is Monday 09:00, then the scheduled target is 18 °C", "Given a base target of 20 °C, when it is Friday 15:00, then the period is Comfort"),
      Feature("ACME-105", "Weekend periods stay the same", "Given a base target of 20 °C, when it is Saturday 07:00, then the scheduled target is 17 °C", "Given a base target of 20 °C, when it is Sunday 12:00, then the period is Comfort"),
      Feature("ACME-105", "Holiday mode overrides the schedule", "Given holiday mode is on, when it is Monday 18:00, then the scheduled target is 12 °C"),
    ]
    : ticket == "ACME-101"
    ?
    [
      Feature("ACME-101", "The target is lowered at night", "Given a target of 20 °C, when it is 23:00, then the effective target is 17 °C", "Given a target of 20 °C, when it is 05:59, then the effective target is 17 °C"),
      Feature("ACME-101", "The set target applies by day", "Given a target of 20 °C, when it is 12:00, then the effective target is 20 °C"),
    ]
    :
    [
      Feature("ACME-102", "Targets outside 5 to 30 °C are rejected", "Given a target of 20 °C, when the user sets 4 °C, then the change is rejected", "Given a target of 20 °C, when the user sets 31 °C, then the change is rejected"),
      Feature("ACME-102", "A rejected target keeps the current target", "Given a target of 20 °C, when the user sets 40 °C, then the target stays 20 °C"),
    ];

  internal static FeatureFile Feature(string key, string rule, params string[] examples) =>
    new() { FileName = $"{key.ToLowerInvariant()}-{GherkinExamples.Slugify(rule)}.feature", Content = GherkinExamples.Feature(key, "Summary", "", rule, examples) };

  private Task<VerificationResult> VerifyAsync(string patch, string ticket, bool failToPass = false, bool passToPass = false) => VerifyAsync(patch, Hidden(ticket), failToPass, passToPass);

  private Task<VerificationResult> VerifyAsync(string patch, IReadOnlyList<FeatureFile> hidden, bool failToPass, bool passToPass = false) =>
    new GitVerifier(new StepBindingScenarioRunner(DemoThermostatBindings.Create(), TimeSpan.FromMinutes(5)), new NoMutationTesting(), TimeSpan.FromMinutes(5))
      .VerifyAsync(new VerificationRequest(_source.Path, _source.BaseCommit, patch, "dotnet test", AcceptanceSuite.Of(hidden), Path.Combine(_work.Path, "verify"), failToPass, passToPass));

  [Fact]
  public async Task VerifyAsync_WhenPassToPassIsAskedForARefactoring_ShouldRunItsTestsAndTheScenariosOnTheBaseCommitToo()
  {
    // REQ-022 AC9, AC10: the characterisation tests of ACME-105 hold on the old HeatingSchedule (5 demo tests, 1 property + 18 cases).
    var result = await VerifyAsync(FakeExecutor.LoadPatch("ACME-105")!, "ACME-105", passToPass: true);

    Assert.Equal((24, 0), (result.BaseTests!.Passed, result.BaseTests.Failed));
    Assert.Equal(6, result.BaseScenarios!.Count(s => s.Passed));
    Assert.Equal((24, 0), (result.Tests.Passed, result.Tests.Failed));
    Assert.Empty(result.NotPassingOnBase);
    Assert.Empty(result.Broken);
  }

  [Fact]
  public async Task VerifyAsync_WhenPassToPassIsAskedAndTheNewTestsNeedTheChange_ShouldFailThemOnTheBaseCommit()
  {
    // The tests of ACME-107 reproduce a bug: on the old code they fail, with the fix they pass.
    var result = await VerifyAsync(FakeExecutor.LoadPatch("ACME-107")!, "ACME-107", passToPass: true);

    Assert.True(result.BaseTests!.Failed > 0);
    Assert.Equal(0, result.Tests.Failed);
    Assert.Equal(2, result.NotPassingOnBase.Count);
  }

  [Fact]
  public async Task VerifyAsync_WhenPassToPassIsAskedAndThePatchChangesNoTestFile_ShouldNotRunTheTestsOnTheBaseCommit()
  {
    const string notes = "diff --git a/docs/notes.md b/docs/notes.md\nnew file mode 100644\n--- /dev/null\n+++ b/docs/notes.md\n@@ -0,0 +1 @@\n+Notes\n";
    var result = await VerifyAsync(notes, "ACME-105", passToPass: true);

    Assert.Null(result.BaseTests);
    Assert.Equal(6, result.BaseScenarios!.Count);
  }

  [Theory]
  [InlineData("tests/ScheduleTests.cs", "tests/ScheduleTests.cs")]
  [InlineData("tests/[Odd]*?Tests.cs", "tests/\\[Odd\\]\\*\\?Tests.cs")]
  public void Pattern_WhenAPathHasWildcards_ShouldEscapeThem(string path, string pattern)
  {
    Assert.Equal(pattern, GitVerifier.Pattern(path));
  }

  [Fact]
  public async Task VerifyAsync_WhenAStepHasNoBinding_ShouldMarkItsScenarioAsNotRunOnTheBaseCommit()
  {
    var hidden = new[]
    {
      Feature("ACME-107", "The screen shows zero", "Given the history is empty, when the energy screen opens, then the screen shows 0 h"),
      Feature("ACME-107", "An empty history averages to zero", "Given no heating hours are recorded, when the energy screen opens, then the average of the last week is 0 hours"),
    };

    var result = await VerifyAsync(FakeExecutor.LoadPatch("ACME-107")!, hidden, failToPass: true);

    var unbound = Assert.Single(result.NotRunOnBase);
    Assert.Contains("No binding for the step", unbound.Message);
    Assert.Contains("the-screen-shows-zero", Assert.Single(result.Scenarios, s => !s.Ran).Feature);
    Assert.Contains("empty-history", Assert.Single(result.Reproducing).Feature);
    Assert.Empty(result.StillFailing);
  }

  [Fact]
  public async Task VerifyAsync_WhenFailToPassIsAskedForAFix_ShouldRunTheScenariosOnTheBaseCommitFirst()
  {
    var result = await VerifyAsync(FakeExecutor.LoadPatch("ACME-107")!, "ACME-107", failToPass: true);

    Assert.True(result.PatchApplied);
    Assert.Equal(0, result.Tests.Failed);
    Assert.Equal(3, result.BaseScenarios!.Count);
    Assert.Equal(2, result.Reproducing.Count);
    Assert.All(result.Reproducing, s => Assert.Contains("empty-history", s.Feature));
    Assert.Equal(3, result.ScenariosPassed);
    Assert.Empty(result.StillFailing);
  }

  [Fact]
  public async Task VerifyAsync_WhenFailToPassIsAskedAndThePatchDoesNotFixTheBug_ShouldNameTheScenariosThatStillFail()
  {
    // The refactoring of ACME-105 does not touch the usage statistics: the bug stays.
    var result = await VerifyAsync(FakeExecutor.LoadPatch("ACME-105")!, "ACME-107", failToPass: true);

    Assert.Equal(2, result.Reproducing.Count);
    Assert.Equal(2, result.StillFailing.Count);
  }

  [Fact]
  public async Task VerifyAsync_WhenFailToPassIsNotAsked_ShouldNotRunTheScenariosOnTheBaseCommit()
  {
    var result = await VerifyAsync(FakeExecutor.LoadPatch("ACME-107")!, "ACME-107");

    Assert.Null(result.BaseScenarios);
    Assert.Empty(result.Reproducing);
  }

  [Fact]
  public async Task VerifyAsync_WhenThePatchIsCorrect_ShouldPassTestsAndEveryHiddenScenario()
  {
    var result = await VerifyAsync(FakeExecutor.LoadPatch("ACME-101")!, "ACME-101");

    Assert.True(result.PatchApplied);
    Assert.Equal((11, 0), (result.Tests.Passed, result.Tests.Failed));
    Assert.Equal((3, 3), (result.ScenariosPassed, result.Scenarios.Count));
  }

  [Fact]
  public async Task VerifyAsync_WhenTheRefactoringKeepsTheBehaviour_ShouldPassTestsAndEveryHiddenScenario()
  {
    // REQ-022: 5 demo tests, 1 property (REQ-bgg8), 15 + 1 + 2 characterisation test cases.
    var result = await VerifyAsync(FakeExecutor.LoadPatch("ACME-105")!, "ACME-105");

    Assert.Equal((24, 0), (result.Tests.Passed, result.Tests.Failed));
    Assert.Equal((6, 6), (result.ScenariosPassed, result.Scenarios.Count));
  }

  [Fact]
  public async Task VerifyAsync_WhenHiddenScenariosOfTheScheduleRunWithoutTheRefactoring_ShouldPassThemOnTheOldCode()
  {
    // The hidden scenarios of ACME-105 describe today's behaviour, so they hold before the refactoring too.
    const string notes = "diff --git a/docs/notes.md b/docs/notes.md\nnew file mode 100644\n--- /dev/null\n+++ b/docs/notes.md\n@@ -0,0 +1 @@\n+Notes\n";
    var result = await VerifyAsync(notes, "ACME-105");

    Assert.Equal((6, 6), (result.ScenariosPassed, result.Scenarios.Count));
  }

  [Fact]
  public async Task VerifyAsync_WhenThePatchHasABugItsOwnTestsMiss_ShouldFailTheHiddenScenarioThatCatchesIt()
  {
    var result = await VerifyAsync(FakeExecutor.LoadPatch("ACME-101", "v1")!, "ACME-101");

    Assert.Equal(0, result.Tests.Failed);
    var failed = Assert.Single(result.Scenarios, s => !s.Passed);
    Assert.Equal("A target of 20 °C (2)", failed.Scenario);
  }

  [Fact]
  public async Task VerifyAsync_WhenThePatchDoesNotApply_ShouldSayNotApplied()
  {
    var result = await VerifyAsync("diff --git a/nope.cs b/nope.cs\n--- a/nope.cs\n+++ b/nope.cs\n@@ -1 +1 @@\n-a\n+b\n", "ACME-101");

    Assert.False(result.PatchApplied);
    Assert.Empty(result.Scenarios);
  }

  [Fact]
  public async Task VerifyAsync_WhenAStepHasNoBinding_ShouldFailThatScenarioWithTheStep()
  {
    var request = new VerificationRequest(_source.Path, _source.BaseCommit, FakeExecutor.LoadPatch("ACME-101")!, "git --version",
      AcceptanceSuite.Of([Feature("ACME-1", "Unknown", "Given a cloud, when it rains, then the lawn grows")]), Path.Combine(_work.Path, "verify"));

    var result = await new GitVerifier(new StepBindingScenarioRunner(DemoThermostatBindings.Create(), TimeSpan.FromMinutes(5)), new NoMutationTesting(), TimeSpan.FromMinutes(5)).VerifyAsync(request);

    Assert.Contains("No binding for the step: a cloud", Assert.Single(result.Scenarios).Message);
  }

  /// <summary>Records what it was asked to mutation-test and answers with a fixed result (REQ-bgg8).</summary>
  private sealed class RecordingMutationTester : IMutationTester
  {
    public static readonly MutationResult Found = new(true, 4, 1, 0, 0, "src/Acme.Thermostat/Thermostat.cs:27 Equality mutation survived");

    public List<(string Checkout, string Patch, MutationSettings Settings, bool PatchApplied)> Calls { get; } = [];

    public Task<MutationResult> RunAsync(string checkout, string patch, MutationSettings settings, CancellationToken ct = default)
    {
      Calls.Add((checkout, patch, settings, File.ReadAllText(Path.Combine(checkout, "src", "Acme.Thermostat", "Thermostat.cs")).Contains("NightSetback", StringComparison.Ordinal)));
      return Task.FromResult(Found);
    }
  }

  private Task<VerificationResult> VerifyWithMutationAsync(RecordingMutationTester tester, string patch, MutationSettings? settings) =>
    new GitVerifier(new StepBindingScenarioRunner(DemoThermostatBindings.Create(), TimeSpan.FromMinutes(5)), tester, TimeSpan.FromMinutes(5))
      .VerifyAsync(new VerificationRequest(_source.Path, _source.BaseCommit, patch, "git --version", AcceptanceSuite.Of([]), Path.Combine(_work.Path, "verify"), Mutation: settings));

  [Fact]
  public async Task VerifyAsync_WhenTheRunTypeAsksForMutationTesting_ShouldMutationTestThePatchedCheckout()
  {
    // REQ-bgg8 AC1: after the tests, on the checkout with the patch applied.
    var tester = new RecordingMutationTester();
    var patch = FakeExecutor.LoadPatch("ACME-101")!;

    var result = await VerifyWithMutationAsync(tester, patch, new MutationSettings(60));

    Assert.Same(RecordingMutationTester.Found, result.Mutation);
    var call = Assert.Single(tester.Calls);
    Assert.Equal((Path.Combine(_work.Path, "verify"), patch, new MutationSettings(60), true), call);
  }

  [Fact]
  public async Task VerifyAsync_WhenTheRunTypeDoesNotAskForMutationTesting_ShouldNotRunIt()
  {
    var tester = new RecordingMutationTester();

    var result = await VerifyWithMutationAsync(tester, FakeExecutor.LoadPatch("ACME-101")!, settings: null);

    Assert.Empty(tester.Calls);
    Assert.Equal("not run: the run type does not ask for it", result.Mutation.Summary);
  }

  [Fact]
  public async Task VerifyAsync_WhenThePatchDoesNotApply_ShouldNotMutationTest()
  {
    var tester = new RecordingMutationTester();

    var result = await VerifyWithMutationAsync(tester, "diff --git a/nope.cs b/nope.cs\n--- a/nope.cs\n+++ b/nope.cs\n@@ -1 +1 @@\n-a\n+b\n", new MutationSettings());

    Assert.Empty(tester.Calls);
    Assert.Equal("not run: the patch did not apply", result.Mutation.Summary);
  }

  [Fact]
  public async Task VerifyAsync_WhenTheTestsFail_ShouldNotMutationTest()
  {
    // REQ-bgg8 AC1: Stryker starts from green tests.
    var tester = new RecordingMutationTester();
    var request = new VerificationRequest(_source.Path, _source.BaseCommit, FakeExecutor.LoadPatch("ACME-101")!, "git no-such-command",
      AcceptanceSuite.Of([]), Path.Combine(_work.Path, "verify"), Mutation: new MutationSettings());

    var result = await new GitVerifier(new StepBindingScenarioRunner(DemoThermostatBindings.Create(), TimeSpan.FromMinutes(5)), tester, TimeSpan.FromMinutes(5)).VerifyAsync(request);

    Assert.Empty(tester.Calls);
    Assert.Equal("not run: the tests failed", result.Mutation.Summary);
  }
}
