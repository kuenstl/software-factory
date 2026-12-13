using Factory.Core.Domain;
using Factory.Core.Refinement;
using Factory.Core.Verification;
using Factory.Executors.Verification;
using Factory.Tests.Support;
using Factory.Web.Hosting;

namespace Factory.Tests.Verification;

/// <summary>
/// REQ-qj87 AC20-AC22, ADR-r9xf: THERMOSTATDEMO-45 on the demo thermostat, with real builds. The hidden scenarios start
/// with a step the repository's <c>ThermostatSteps</c> binds, which keeps its thermostat private. The generated steps
/// asked the agent for <c>ThermostatSteps.CurrentThermostat</c>; the agent added it, verification put the step folder
/// back, and every run failed. Steps that share the thermostat through a context class pass with a product-only patch.
/// </summary>
public sealed class SeamInTestCodeTests : IAsyncLifetime
{
  private const string Project = "tests/Acme.Thermostat.Tests";
  private const string Steps = Project + "/Steps";
  private const string Generated = Steps + "/Generated/THERMOSTATDEMO45Steps.cs";
  private const string ThermostatSteps = Steps + "/ThermostatSteps.cs";
  private const string TestSeam = "Thermostat ThermostatSteps.CurrentThermostat { get; }";
  private const string BoostSeam = "void Thermostat.Boost(TimeOnly at)";

  // The steps as the step writer wrote them for THERMOSTATDEMO-45: Boost on the thermostat a repository step created.
  private const string StepsOnTestCode = """
    #pragma warning disable
    using Reqnroll;

    namespace Acme.Thermostat.Tests.Steps.Generated;

    [Binding]
    public sealed class THERMOSTATDEMO45Steps(ThermostatSteps thermostat)
    {
        [StepDefinition(@"^Boost is pressed$")]
        public void BoostIsPressed() => thermostat.CurrentThermostat.Boost(new TimeOnly(12, 0));
    }

    """;

  // The repaired steps (ADR-r9xf): the thermostat lives in a context class Reqnroll injects into both binding classes.
  private const string StepsOnContext = """
    #pragma warning disable
    using Reqnroll;

    namespace Acme.Thermostat.Tests.Steps.Generated;

    [Binding]
    public sealed class THERMOSTATDEMO45Steps(ThermostatContext context)
    {
        [StepDefinition(@"^Boost is pressed$")]
        public void BoostIsPressed() => context.Thermostat.Boost(new TimeOnly(12, 0));
    }

    """;

  private const string Context = """
    namespace Acme.Thermostat.Tests.Steps;

    /// <summary>The scenario's thermostat, shared by every binding class through Reqnroll's context injection.</summary>
    public sealed class ThermostatContext
    {
        public Thermostat Thermostat { get; set; } = new(20.0);
    }

    """;

  private readonly TempDirectory _work = new();
  private DemoSourceRepository _source = null!;

  public async Task InitializeAsync() => _source = await DemoSourceRepository.CreateAsync();

  public async Task DisposeAsync()
  {
    await _source.DisposeAsync();
    _work.Dispose();
  }

  private static FeatureFile[] Hidden() =>
    [GitVerifierTests.Feature("THERMOSTATDEMO-45", "Boost start", "Given a thermostat with a target of 20.0 °C, when Boost is pressed, then the effective target is 22.0 °C")];

  private static ReqnrollScenarioRunner Runner() => new(new ReqnrollScenarios(Project, Steps), TimeSpan.FromMinutes(5));

  private async Task<string> CheckoutAsync(string name)
  {
    var checkout = Path.Combine(_work.Path, name);
    await Git.RunAsync(_work.Path, "clone", "--quiet", _source.Path, checkout);
    return checkout;
  }

  /// <summary>The agent's product change: Boost raises the target by 2 °C for 30 minutes.</summary>
  private static async Task AddBoostAsync(string checkout)
  {
    var path = Path.Combine(checkout, "src/Acme.Thermostat/Thermostat.cs");
    var code = await File.ReadAllTextAsync(path);
    code = code.Replace(
      "    public double EffectiveTarget(TimeOnly time) => TargetTemperature;",
      """
          private TimeOnly? _boostFrom;

          public void Boost(TimeOnly at) => _boostFrom = at;

          public double EffectiveTarget(TimeOnly time) =>
              _boostFrom is { } from && time >= from && time < from.AddMinutes(30) ? TargetTemperature + 2.0 : TargetTemperature;
      """,
      StringComparison.Ordinal);
    Assert.Contains("public void Boost(TimeOnly at)", code, StringComparison.Ordinal);
    await File.WriteAllTextAsync(path, code);
  }

  [Fact]
  public async Task RunAsync_WhenThePatchAddsTheSeamToTheRepositorysStepClass_ShouldNameTheMemberVerificationPutBack()
  {
    // As in runs 9-11: the agent adds Boost and CurrentThermostat; the step folder goes back to the base commit.
    var checkout = await CheckoutAsync("as-run");
    await AddBoostAsync(checkout);
    var steps = Path.Combine(checkout, ThermostatSteps);
    await File.WriteAllTextAsync(steps, (await File.ReadAllTextAsync(steps)).Replace(
      "    private Thermostat _thermostat = new(20.0);", "    private Thermostat _thermostat = new(20.0);\n\n    public Thermostat CurrentThermostat => _thermostat;", StringComparison.Ordinal));
    var suite = new AcceptanceSuite(Hidden(), [new GeneratedFile { Path = Generated, Content = StepsOnTestCode }], Project, CodeSeam.Members([BoostSeam, TestSeam]), Steps, CodeSeam.Types([BoostSeam, TestSeam]));

    var outcome = Assert.Single(await Runner().RunAsync(checkout, suite));

    Assert.True(outcome.NeedsSeam && !outcome.Ran, outcome.Message);
    Assert.StartsWith(ScenarioOutcome.NeedsTheSeam + "CurrentThermostat; CS1061: 'ThermostatSteps' does not contain a definition for 'CurrentThermostat'", outcome.Message, StringComparison.Ordinal);
    Assert.StartsWith(ScenarioOutcome.SeamNotProvided + "CurrentThermostat;", outcome.AfterPatch, StringComparison.Ordinal);
  }

  [Fact]
  public async Task TestSeam_WhenTheSeamAddsToTheRepositorysStepClass_ShouldFindIt()
  {
    // AC20: the check finds the entry before approval, from the test project at the base commit.
    var checkout = await CheckoutAsync("check");
    var written = new AcceptanceSteps { Project = Project, Steps = Steps, Seam = [BoostSeam, TestSeam], Files = [new GeneratedFile { Path = Generated, Content = StepsOnTestCode }] };

    Assert.Equal([TestSeam], RefinementService.TestSeam(written, checkout));
  }

  [Fact]
  public async Task RunAsync_WhenTheStepsShareTheThermostatThroughAContext_ShouldFailTodayAndPassWithAProductOnlyPatch()
  {
    // AC21: the repaired steps rewrite ThermostatSteps to use the context; the seam is product code alone.
    var baseCheckout = await CheckoutAsync("repaired-base");
    var original = await File.ReadAllTextAsync(Path.Combine(baseCheckout, ThermostatSteps));
    var rewritten = original
      .Replace("    private Thermostat _thermostat = new(20.0);", "    private readonly ThermostatContext _context;\n\n    public ThermostatSteps(ThermostatContext context) => _context = context;", StringComparison.Ordinal)
      .Replace("_thermostat", "_context.Thermostat", StringComparison.Ordinal);
    GeneratedFile[] files =
    [
      new() { Path = Generated, Content = StepsOnContext },
      new() { Path = ThermostatSteps, Content = rewritten },
      new() { Path = Steps + "/ThermostatContext.cs", Content = Context },
    ];
    var written = new AcceptanceSteps { Project = Project, Steps = Steps, Seam = [BoostSeam], Files = [.. files] };
    var suite = new AcceptanceSuite(Hidden(), files, Project, CodeSeam.Members([BoostSeam]), Steps, CodeSeam.Types([BoostSeam]));
    Assert.Empty(RefinementService.TestSeam(written, baseCheckout));

    var today = Assert.Single(await Runner().RunAsync(baseCheckout, suite));
    var patched = await CheckoutAsync("repaired-patched");
    await AddBoostAsync(patched);
    var afterPatch = Assert.Single(await Runner().RunAsync(patched, suite));

    Assert.True(today.NeedsSeam, today.Message);
    Assert.StartsWith(ScenarioOutcome.NeedsTheSeam + "Boost; CS1061:", today.Message, StringComparison.Ordinal);
    Assert.True(afterPatch.Ran && afterPatch.Passed, afterPatch.Message);
  }
}
