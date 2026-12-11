using Factory.Core.Domain;
using Factory.Executors.Verification;
using Factory.Tests.Support;

namespace Factory.Tests.Verification;

/// <summary>REQ-002 AC22: the draft's hidden scenarios on today's code, on a clean clone.</summary>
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

  private Task<IReadOnlyList<Core.Verification.ScenarioOutcome>> RunAsync(IReadOnlyList<HiddenScenario> hidden) =>
    new GitScenarioBaseline(new StepBindingScenarioRunner(DemoThermostatBindings.Create(), TimeSpan.FromMinutes(5)))
      .RunAsync(_source.Path, _source.BaseCommit, hidden, Path.Combine(_work.Path, "check"));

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
}
