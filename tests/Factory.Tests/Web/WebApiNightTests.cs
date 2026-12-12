using System.Net.Http.Json;
using Factory.Tests.Acceptance.Steps;
using Factory.Tests.Support;
using Factory.Web.Api;

namespace Factory.Tests.Web;

/// <summary>REQ-019: the JSON API after a demo night, so the run list, the metrics and the review board have content.</summary>
public sealed class WebApiNightTests : IDisposable
{
  private readonly DemoHarness _demo = new();

  public void Dispose() => _demo.Dispose();

  private async Task RunNightAsync()
  {
    await _demo.ApproveAsync("ACME-101", "ACME-102");
    await _demo.PlanNowAsync("ACME-101", "v1", "v2");
    await _demo.PlanNowAsync("ACME-102", "v2");
    await _demo.TickAsync(); // at most two runs at a time
    await _demo.TickAsync();
  }

  private async Task<T> GetAsync<T>(string path) => (await _demo.App.CreateClient().GetFromJsonAsync<T>(path, WebApiSteps.Json))!;

  [Fact]
  public async Task Runs_AfterANight_ShouldListEveryRunWithItsResultNewestFirst()
  {
    await RunNightAsync();

    var report = await GetAsync<RunListDto>("/api/runs");

    Assert.Equal(3, report.Rows.Count);
    Assert.True(report.Rows[0].Run.Id > report.Rows[^1].Run.Id);
    var published = report.Rows.First(r => r.PullRequestId is not null);
    Assert.True(published.Verified);
    Assert.NotNull(published.Branch);
    Assert.True(published.Tokens > 0);
    var rejected = Assert.Single(report.Rows, r => r.Run.TicketKey == "ACME-102");
    Assert.NotEmpty(rejected.GuardFindings);
    Assert.Null(rejected.FailureCategory); // a rejection is explained by the guard findings
  }

  [Fact]
  public async Task Run_AfterANight_ShouldShowWhatThePublishedRunDidAndItsTrajectory()
  {
    await RunNightAsync();
    var id = (await GetAsync<RunListDto>("/api/runs")).Rows.First(r => r.PullRequestId is not null).Run.Id;

    var run = await GetAsync<RunDetailDto>($"/api/runs/{id}");

    Assert.True(run.Ended);
    Assert.Equal(id, run.Row.Run.Id);
    Assert.NotEmpty(run.Summary);
    Assert.NotEmpty(run.StepsTaken);
    Assert.NotEmpty(run.TestCommand);
    Assert.NotEmpty(run.TestOutput);
    Assert.StartsWith("diff --git", run.Patch);
    Assert.NotEmpty(run.Trajectory);
    Assert.Equal(run.Trajectory.Count, run.TrajectoryLines);
  }

  [Fact]
  public async Task Run_WhenItHasNotStarted_ShouldSayItHasNotEnded()
  {
    await _demo.ApproveAsync("ACME-101");
    await _demo.PlanNowAsync("ACME-101", "v2");
    var id = (await GetAsync<RunListDto>("/api/runs")).Rows.Single().Run.Id;

    var run = await GetAsync<RunDetailDto>($"/api/runs/{id}");

    Assert.Equal((false, "", 0), (run.Ended, run.Summary, run.Trajectory.Count));
  }

  [Fact]
  public async Task Run_WhenThereIsNoSuchRun_ShouldBeNotFound()
  {
    var response = await _demo.App.CreateClient().GetAsync("/api/runs/999");

    Assert.Equal(System.Net.HttpStatusCode.NotFound, response.StatusCode);
  }

  [Fact]
  public async Task Metrics_AfterANight_ShouldRateTheRunsAndCompareTheAbPair()
  {
    await RunNightAsync();

    var metrics = await GetAsync<MetricsDto>("/api/metrics");

    Assert.Equal(3, metrics.EndedRuns);
    Assert.Equal(new RatioDto(2, 3), metrics.Autonomy.WithoutHelp);
    Assert.Equal(new RatioDto(1, 3), metrics.Autonomy.Rejected);
    Assert.Equal(new RatioDto(3, 4), metrics.Autonomy.ScenariosPassed);
    Assert.Equal(new CauseCountDto("missing tests", 1), Assert.Single(metrics.Autonomy.Causes));
    Assert.Equal(2, metrics.Cost.PullRequests);
    Assert.Equal(new RatioDto(2, 3), metrics.Gates.Single(g => g.Name == "Patch guard").Passed);
    Assert.Equal(2, metrics.Gates.Single(g => g.Name == "AI review").Passed.Of);
    Assert.NotNull(metrics.LeadTime.MedianLead);
    var experiment = Assert.Single(metrics.Experiments);
    Assert.Equal(2, experiment.Runs.Count);
    Assert.Equal("v2", experiment.Runs.Single(r => r.Run.Id == experiment.Better).Run.PromptVersion);
  }

  [Fact]
  public async Task ReviewBoard_AfterANight_ShouldListTheReviewedHunksAndFindings()
  {
    await RunNightAsync();

    var board = await GetAsync<List<BoardEntryDto>>("/api/review");

    // Both versions of the A/B pair opened a pull request.
    Assert.Equal(2, board.Count);
    Assert.All(board, entry => Assert.NotEmpty(entry.Review!.Hunks));
    Assert.Contains(board, entry => entry.Findings.Count > 0);
  }

  [Fact]
  public async Task RunPlanner_AfterPlanning_ShouldListTheRunsOfTonight()
  {
    await _demo.ApproveAsync("ACME-101");
    await _demo.PlanNowAsync("ACME-101", "v1", "v2");

    var planner = await GetAsync<PlannerDto>("/api/runs/planner");

    Assert.Equal(2, planner.Runs.Count);
    Assert.All(planner.Runs, r => Assert.True(r.AbTest && r.StartsNow));
  }
}
