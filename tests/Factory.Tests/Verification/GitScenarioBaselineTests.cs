using Factory.Core.Domain;
using Factory.Executors.Verification;
using Factory.Tests.Support;

namespace Factory.Tests.Verification;

/// <summary>REQ-002 AC22: the draft's hidden scenarios on today's code, on a clean clone; unbound steps apart (ADR-0081).</summary>
public sealed class GitScenarioBaselineTests : IAsyncLifetime
{
  private readonly TempDirectory _work = new();
  private DemoSourceRepository _source = null!;

  public async Task InitializeAsync() => _source = await DemoSourceRepository.CreateAsync();

  public async Task DisposeAsync()
  {
    await _source.DisposeAsync();
    _work.Dispose();
  }

  private Task<IReadOnlyList<Core.Verification.ScenarioOutcome>> RunAsync(IReadOnlyList<FeatureFile> hidden, StepBindings? bindings = null) =>
    new GitScenarioBaseline(new StepBindingScenarioRunner(bindings ?? DemoThermostatBindings.Create(), TimeSpan.FromMinutes(5)))
      .RunAsync(_source.Path, _source.BaseCommit, Core.Verification.AcceptanceSuite.Of(hidden), Path.Combine(_work.Path, "check"));

  [Fact]
  public async Task RunAsync_WhenOneRuleIsAlreadyTrueToday_ShouldPassItAndFailTheOthers()
  {
    var outcomes = await RunAsync(GitVerifierTests.Hidden("ACME-101"));

    Assert.Contains("by-day", Assert.Single(outcomes, o => o.Ran && o.Passed).Feature);
    Assert.All(outcomes.Where(o => !o.Feature.Contains("by-day")), o => Assert.False(o.Passed));
  }

  [Fact]
  public async Task RunAsync_WhenTheScenariosDescribeTodaysBehaviour_ShouldPassThemAll()
  {
    var outcomes = await RunAsync(GitVerifierTests.Hidden("ACME-105"));

    Assert.NotEmpty(outcomes);
    Assert.All(outcomes, o => Assert.True(o.Ran && o.Passed, o.Message));
  }

  private static readonly FeatureFile[] BoundAndUnbound =
  [
    GitVerifierTests.Feature("ACME-1", "Bound", "Given a target of 20 °C, when it is 12:00, then the effective target is 20 °C"),
    GitVerifierTests.Feature("ACME-1", "Unbound", "Given firmware 3.0.0 is installed, when it is 12:00, then the effective target is 20 °C"),
  ];

  [Fact]
  public async Task RunAsync_WhenAStepHasNoBinding_ShouldMarkOnlyThatScenarioAsUnbound()
  {
    var outcomes = await RunAsync(BoundAndUnbound);

    var unbound = Assert.Single(outcomes, o => o.Unbound);
    Assert.Contains("unbound", unbound.Feature);
    Assert.False(unbound.Ran);
    Assert.True(Assert.Single(outcomes, o => !o.Unbound).Ran);
  }

  [Fact]
  public async Task RunAsync_WhenTheScenariosDoNotBuild_ShouldMarkOnlyTheScenarioWithoutABindingAsUnbound()
  {
    var demo = DemoThermostatBindings.Create();
    var broken = demo with { Setup = demo.Setup + " var missing = new ClassAddedByTheTicket();" };

    var outcomes = await RunAsync(BoundAndUnbound, broken);

    Assert.All(outcomes, o => Assert.False(o.Ran, o.Scenario));
    Assert.Contains("unbound", Assert.Single(outcomes, o => o.Unbound).Feature);
  }
}
