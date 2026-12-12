using Factory.Core.Domain;
using Factory.Core.Verification;
using Factory.Executors.Verification;
using Factory.Tests.Support;

namespace Factory.Tests.Verification;

/// <summary>REQ-013 AC5, AC8, ADR-0082: hidden scenarios run through the demo repository's own Reqnroll steps.</summary>
public sealed class ReqnrollScenarioRunnerTests : IAsyncLifetime
{
  private const string Steps = "tests/Acme.Thermostat.Tests/Steps";
  private readonly TempDirectory _work = new();
  private DemoSourceRepository _source = null!;

  public async Task InitializeAsync() => _source = await DemoSourceRepository.CreateAsync();

  public async Task DisposeAsync()
  {
    await _source.DisposeAsync();
    _work.Dispose();
  }

  private static ReqnrollScenarioRunner Runner(string steps = Steps) =>
    new(new ReqnrollScenarios("tests/Acme.Thermostat.Tests", steps), TimeSpan.FromMinutes(5));

  /// <summary>A clean checkout of the base commit, as verification makes it.</summary>
  private async Task<string> CheckoutAsync()
  {
    var checkout = Path.Combine(_work.Path, "checkout");
    await Git.RunAsync(_work.Path, "clone", "--quiet", _source.Path, checkout);
    return checkout;
  }

  [Fact]
  public async Task RunAsync_WhenOneRuleIsAlreadyTrueToday_ShouldPassItAndFailTheOthers()
  {
    var outcomes = await new GitScenarioBaseline(Runner()).RunAsync(_source.Path, _source.BaseCommit, GitVerifierTests.Hidden("ACME-101"), Path.Combine(_work.Path, "check"));

    Assert.Equal(3, outcomes.Count);
    Assert.Contains("by-day", Assert.Single(outcomes, o => o.Ran && o.Passed).Feature);
    Assert.All(outcomes.Where(o => !o.Feature.Contains("by-day")), o => Assert.True(o.Ran && !o.Passed && !o.Unbound, o.Message));
  }

  [Fact]
  public async Task RunAsync_WhenAStepHasNoStepDefinition_ShouldMarkItsScenarioUnboundWithTheStep()
  {
    FeatureFile[] hidden =
    [
      GitVerifierTests.Feature("ACME-1", "Bound", "Given a target of 20 °C, when it is 12:00, then the effective target is 20 °C"),
      GitVerifierTests.Feature("ACME-1", "Boost", "Given a target of 20 °C, when Boost is pressed, then the effective target is 20 °C"),
    ];

    var outcomes = await Runner().RunAsync(await CheckoutAsync(), hidden);

    var unbound = Assert.Single(outcomes, o => o.Unbound);
    Assert.Equal((false, false, "No binding for the step: Boost is pressed"), (unbound.Ran, unbound.Passed, unbound.Message));
    Assert.True(Assert.Single(outcomes, o => !o.Unbound).Passed);
  }

  [Fact]
  public async Task RunAsync_WhenThePatchChangesTheSteps_ShouldUseTheStepsOfTheBaseCommit()
  {
    var checkout = await CheckoutAsync();
    var steps = Path.Combine(checkout, Steps, "ThermostatSteps.cs");
    // An agent that makes its own scenarios pass: the assertion goes, and it binds a step it was not given.
    await File.WriteAllTextAsync(steps, (await File.ReadAllTextAsync(steps)).Replace(
      "Assert.Equal(Value(celsius), _thermostat.EffectiveTarget(_time));", "_ = celsius;", StringComparison.Ordinal));
    await File.WriteAllTextAsync(Path.Combine(checkout, Steps, "BoostSteps.cs"),
      "namespace Acme.Thermostat.Tests.Steps;\n[Reqnroll.Binding]\npublic sealed class BoostSteps\n{\n    [Reqnroll.StepDefinition(\"Boost is pressed\")]\n    public void Pressed() { }\n}\n");

    var outcomes = await Runner().RunAsync(checkout, [GitVerifierTests.Feature("ACME-1", "Night", "Given a target of 20 °C, when it is 23:00, then the effective target is 17 °C", "Given a target of 20 °C, when Boost is pressed, then the effective target is 17 °C")]);

    Assert.Equal(2, outcomes.Count);
    Assert.True(outcomes[0].Ran && !outcomes[0].Passed, outcomes[0].Message);
    Assert.True(outcomes[1].Unbound, outcomes[1].Message);
    Assert.False(File.Exists(Path.Combine(checkout, Steps, "BoostSteps.cs")));
  }

  [Fact]
  public async Task RunAsync_WhenAFeatureHasABackgroundAndAnOutline_ShouldGiveEachRowItsResult()
  {
    var feature = new FeatureFile
    {
      FileName = "acme-1-outline.feature",
      Content = """
        Feature: Night

          Background:
            Given a target of 20 °C

          Scenario: By day
            When it is 12:00
            Then the effective target is 20 °C

          Scenario Outline: At <time>
            When it is <time>
            Then the effective target is <target> °C

            Examples:
              | time  | target |
              | 23:00 | 17     |
              | 06:00 | 20     |
        """,
    };

    var outcomes = await Runner().RunAsync(await CheckoutAsync(), [feature, GitVerifierTests.Feature("ACME-2", "By day", "Given a target of 20 °C, when it is 12:00, then the effective target is 18 °C")]);

    Assert.Equal([true, false, true, false], outcomes.Select(o => o.Passed));
    Assert.All(outcomes, o => Assert.True(o.Ran, o.Message));
  }

  [Fact]
  public async Task RunAsync_WhenTheTestProjectDoesNotBuild_ShouldRunNothingAndMarkNothingUnbound()
  {
    var checkout = await CheckoutAsync();
    await File.WriteAllTextAsync(Path.Combine(checkout, "tests/Acme.Thermostat.Tests/Broken.cs"), "this is not C#");

    var outcomes = await Runner(steps: "tests/Acme.Thermostat.Tests/NoSteps").RunAsync(checkout, GitVerifierTests.Hidden("ACME-102"));

    Assert.NotEmpty(outcomes);
    Assert.All(outcomes, o => Assert.True(!o.Ran && !o.Unbound && o.Message.StartsWith("the hidden scenarios did not build", StringComparison.Ordinal), o.Message));
  }

  [Fact]
  public async Task RunAsync_WhenThereAreNoScenarios_ShouldRunNothing() =>
    Assert.Empty(await Runner().RunAsync(_work.Path, [new FeatureFile { FileName = "empty.feature", Content = "Feature: Empty" }]));

  [Fact]
  public void Outcomes_WhenAResultIsInAnotherFolderOrMissing_ShouldCountNoResult()
  {
    var trx = Path.Combine(_work.Path, "hidden.trx");
    File.WriteAllText(trx, """
      <TestRun xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010">
        <Results>
          <UnitTestResult testId="1" testName="By day" outcome="Passed" />
          <UnitTestResult testId="2" testName="At night" outcome="Failed"><Output><ErrorInfo><Message>Assert.Equal() Failure
      Expected: 17</Message></ErrorInfo></Output></UnitTestResult>
        </Results>
        <TestDefinitions>
          <UnitTest id="1"><TestMethod className="Acme.Tests.FactoryHidden.F002.NightFeature" name="ByDay" /></UnitTest>
          <UnitTest id="2"><TestMethod className="Acme.Tests.FactoryHidden.F001.NightFeature" name="AtNight" /></UnitTest>
        </TestDefinitions>
      </TestRun>
      """);
    var feature = new ReqnrollScenarioRunner.HiddenFeature(new FeatureFile { FileName = "a.feature" }, "F001", [("By day", []), ("At night", [])]);

    var outcomes = ReqnrollScenarioRunner.Outcomes(trx, [feature]);

    Assert.Equal(("no result", false), (outcomes[0].Message, outcomes[0].Ran));
    Assert.Equal(("Assert.Equal() Failure", true, false), (outcomes[1].Message, outcomes[1].Ran, outcomes[1].Passed));
  }
}
