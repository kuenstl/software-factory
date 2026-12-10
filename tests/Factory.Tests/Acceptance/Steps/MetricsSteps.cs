using System.Net.Http.Json;
using Factory.Web.Api;
using Reqnroll;

namespace Factory.Tests.Acceptance.Steps;

/// <summary>Step bindings of Metrics.feature (REQ-035), read from the API as the UI reads them.</summary>
[Binding]
public sealed class MetricsSteps(DemoContext demo)
{
  private MetricsDto? _metrics;

  [When("I open the metrics page")]
  public async Task WhenIOpenTheMetricsPage() => _metrics = await ReadAsync(demo);

  [Then(@"^(\d+) of (\d+) ended runs finished without help$")]
  public void ThenRunsFinishedWithoutHelp(int count, int of) => Assert.Equal(new RatioDto(count, of), Metrics.Autonomy.WithoutHelp);

  [Then(@"^the hidden scenarios passed (\d+) of (\d+)$")]
  public void ThenTheScenariosPassed(int count, int of) => Assert.Equal(new RatioDto(count, of), Metrics.Autonomy.ScenariosPassed);

  [Then(@"^the gate ""([\w ]+)"" passed (\d+) of (\d+)$")]
  public void ThenTheGatePassed(string gate, int count, int of) => Assert.Equal(new RatioDto(count, of), Assert.Single(Metrics.Gates, g => g.Name == gate).Passed);

  [Then(@"^the tokens per pull request are all tokens divided by (\d+) pull requests$")]
  public void ThenTheTokensPerPullRequest(int pullRequests)
  {
    Assert.True(Metrics.Cost.Tokens > 0);
    Assert.Equal((pullRequests, Metrics.Cost.Tokens / pullRequests), (Metrics.Cost.PullRequests, Metrics.Cost.PerPullRequest!.Value));
  }

  [Then("the metrics page says there is nothing to measure yet")]
  public void ThenThereIsNothingToMeasure()
  {
    Assert.Equal(0, Metrics.EndedRuns);
    Assert.Equal(new RatioDto(0, 0), Metrics.Autonomy.WithoutHelp);
  }

  private MetricsDto Metrics => _metrics ?? throw new InvalidOperationException("Open the metrics page first.");

  /// <summary>The metrics as the UI reads them from the API (REQ-019).</summary>
  public static async Task<MetricsDto> ReadAsync(DemoContext demo)
  {
    using var client = demo.RequireApp().CreateClient();
    return (await client.GetFromJsonAsync<MetricsDto>("/api/metrics", WebApiSteps.Json))!;
  }
}
