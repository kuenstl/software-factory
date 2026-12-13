using Factory.Core.Domain;
using Factory.Core.Verification;
using Factory.Executors.Verification;
using Factory.Tests.Support;

namespace Factory.Tests.Verification;

/// <summary>REQ-013 AC5, AC8, ADR-0085: hidden scenarios run through the demo repository's own Reqnroll steps.</summary>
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
    var outcomes = await new GitScenarioBaseline(Runner()).RunAsync(_source.Path, _source.BaseCommit, AcceptanceSuite.Of(GitVerifierTests.Hidden("ACME-101")), Path.Combine(_work.Path, "check"));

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

  // REQ-qj87 AC2, AC3, AC6 (ADR-phw6): the factory's generated steps and project.
  private const string BoostSteps = """
    using Reqnroll;

    namespace Acme.Thermostat.Tests.Steps.Generated;

    [Binding]
    public sealed class ACME1Steps
    {
        [StepDefinition(@"^Boost is pressed$")]
        public void BoostIsPressed() { }
    }
    """;

  private static FeatureFile[] BoostFeature() =>
    [GitVerifierTests.Feature("ACME-1", "Boost", "Given a target of 20 °C, when Boost is pressed, then the effective target is 20 °C")];

  [Fact]
  public async Task RunAsync_WhenTheSuiteHasGeneratedSteps_ShouldBindItsStepsWithThem()
  {
    var suite = new AcceptanceSuite(BoostFeature(), [new GeneratedFile { Path = $"{Steps}/Generated/ACME1Steps.cs", Content = BoostSteps }]);

    var outcome = Assert.Single(await Runner().RunAsync(await CheckoutAsync(), suite));

    Assert.True(outcome.Ran && outcome.Passed, outcome.Message);
  }

  [Fact]
  public async Task RunAsync_WhenThePatchPutAFileWhereAGeneratedStepGoes_ShouldUseTheStoredSteps()
  {
    var checkout = await CheckoutAsync();
    var path = Path.Combine(checkout, Steps, "Generated", "ACME1Steps.cs");
    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
    await File.WriteAllTextAsync(path, BoostSteps.Replace("public void BoostIsPressed() { }", "public void BoostIsPressed() { }\n    [StepDefinition(@\"^the effective target is 99 °C$\")]\n    public void Anything() { }", StringComparison.Ordinal));
    FeatureFile[] hidden = [GitVerifierTests.Feature("ACME-1", "Boost", "Given a target of 20 °C, when Boost is pressed, then the effective target is 99 °C")];

    var outcome = Assert.Single(await Runner().RunAsync(checkout, new AcceptanceSuite(hidden, [new GeneratedFile { Path = $"{Steps}/Generated/ACME1Steps.cs", Content = BoostSteps }])));

    Assert.True(outcome.Ran && !outcome.Passed, outcome.Message);
  }

  [Fact]
  public async Task RunAsync_WhenTheBuildFailsOnlyForTheCodeSeam_ShouldMarkEveryScenarioAsNeedingIt()
  {
    var steps = BoostSteps.Replace("public void BoostIsPressed() { }", "public void BoostIsPressed() => new Thermostat(20.0).PressBoost();", StringComparison.Ordinal);
    var suite = new AcceptanceSuite(BoostFeature(), [new GeneratedFile { Path = $"{Steps}/Generated/ACME1Steps.cs", Content = steps }], SeamMembers: ["PressBoost"]);

    var outcome = Assert.Single(await Runner().RunAsync(await CheckoutAsync(), suite));

    Assert.Equal((false, false, true), (outcome.Ran, outcome.Unbound, outcome.NeedsSeam));
    Assert.StartsWith(Seam("PressBoost"), outcome.Message, StringComparison.Ordinal);
  }

  [Fact]
  public async Task RunAsync_WhenTheBuildMissesOnlyPartOfTheSeam_ShouldNameOnlyThatPartAndItsError()
  {
    // REQ-qj87 AC22: as in THERMOSTATDEMO-45, the patch provided some of the seam; the message names what is missing.
    var steps = BoostSteps.Replace("public void BoostIsPressed() { }", "public void BoostIsPressed() => new Thermostat(20.0).PressBoost();", StringComparison.Ordinal);
    var suite = new AcceptanceSuite(BoostFeature(), [new GeneratedFile { Path = $"{Steps}/Generated/ACME1Steps.cs", Content = steps }], SeamMembers: ["SetTarget", "PressBoost"]);

    var outcome = Assert.Single(await Runner().RunAsync(await CheckoutAsync(), suite));

    Assert.True(outcome.NeedsSeam, outcome.Message);
    Assert.StartsWith(Seam("PressBoost"), outcome.Message, StringComparison.Ordinal);
    Assert.DoesNotContain("SetTarget", outcome.Message, StringComparison.Ordinal);
  }

  // The message of a scenario that needs the seam: the missing member, then the compiler's error naming it (REQ-qj87 AC22).
  private static string Seam(string member) =>
    $"{ScenarioOutcome.NeedsTheSeam}{member}; CS1061: 'Thermostat' does not contain a definition for '{member}'";

  [Fact]
  public async Task RunAsync_WhenTheBuildFailsOnlyForTheSeamAndAStepHasNoDefinition_ShouldMarkThatScenarioUnbound()
  {
    // REQ-qj87 AC17: a near miss of the repository's "a (thermostat with a )target of" step, as a real writer left it.
    var steps = BoostSteps.Replace("public void BoostIsPressed() { }", "public void BoostIsPressed() => new Thermostat(20.0).PressBoost();", StringComparison.Ordinal);
    FeatureFile[] hidden =
    [
      .. BoostFeature(),
      GitVerifierTests.Feature("ACME-1", "Set", "Given a thermostat with a set target of 20 °C, when Boost is pressed, then the effective target is 20 °C"),
    ];
    var suite = new AcceptanceSuite(hidden, [new GeneratedFile { Path = $"{Steps}/Generated/ACME1Steps.cs", Content = steps }], SeamMembers: ["PressBoost"]);

    var outcomes = await Runner().RunAsync(await CheckoutAsync(), suite);

    Assert.Equal(2, outcomes.Count);
    Assert.Equal((false, true), (outcomes[0].Unbound, outcomes[0].NeedsSeam));
    Assert.StartsWith(Seam("PressBoost"), outcomes[0].Message, StringComparison.Ordinal);
    Assert.Equal((false, true, true, "No binding for the step: a thermostat with a set target of 20 °C"), (outcomes[1].Ran, outcomes[1].Unbound, outcomes[1].NeedsSeam, outcomes[1].Message));
  }

  [Fact]
  public async Task RunAsync_WhenTheRepositoryHasNoReqnrollProject_ShouldRunInTheGeneratedProject()
  {
    const string Project = "tests/Acceptance";
    var csproj = AcceptanceSuiteWriter.ProjectFile(AcceptanceSuiteWriter.Relative(Project, "src/Acme.Thermostat/Acme.Thermostat.csproj"), "net10.0");
    var steps = """
      using Acme.Thermostat;
      using Reqnroll;

      namespace Acceptance.Steps.Generated;

      [Binding]
      public sealed class ACME1Steps
      {
          private Thermostat _thermostat = new(20.0);
          private TimeOnly _time = new(12, 0);

          [StepDefinition(@"^a target of 20 °C$")]
          public void ATarget() => _thermostat = new Thermostat(20.0);

          [StepDefinition(@"^it is 23:00$")]
          public void Night() => _time = new TimeOnly(23, 0);

          [StepDefinition(@"^the effective target is 17 °C$")]
          public void Lowered() => Assert.Equal(17.0, _thermostat.EffectiveTarget(_time));
      }
      """;
    var suite = new AcceptanceSuite(
      [GitVerifierTests.Feature("ACME-1", "Night", "Given a target of 20 °C, when it is 23:00, then the effective target is 17 °C")],
      [new GeneratedFile { Path = $"{Project}/Acceptance.csproj", Content = csproj }, new GeneratedFile { Path = $"{Project}/Steps/Generated/ACME1Steps.cs", Content = steps }],
      Project);

    var outcome = Assert.Single(await Runner("tests/Missing/Steps").RunAsync(await CheckoutAsync(), suite));

    // The demo thermostat has no night mode yet: the scenario ran in the factory's project and fails today.
    Assert.True(outcome.Ran && !outcome.Passed && !outcome.Unbound, outcome.Message);
  }
}
