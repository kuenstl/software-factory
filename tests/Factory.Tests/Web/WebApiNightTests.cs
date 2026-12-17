using System.Net.Http.Json;
using Factory.Core.Domain;
using Factory.Persistence;
using Factory.Tests.Acceptance.Steps;
using Factory.Tests.Support;
using Factory.Web.Api;
using Microsoft.EntityFrameworkCore;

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
  public async Task RunAgain_WhenTheRunFailed_ShouldStartTheSameRunTypeVersionAndExecutor()
  {
    await RunNightAsync();
    var failed = await FailOneRunAsync("ACME-101", "v2");

    var response = await ReadAsync<PlanRunsResponse>(await PostAsync($"/api/runs/{failed.Id}/again"));

    Assert.True(response.Accepted, string.Join("; ", response.Problems));
    var run = Assert.Single(response.Runs);
    Assert.True(run.Id > failed.Id);
    Assert.Equal(("ACME-101", failed.RunType, "v2", failed.Executor, RunStatus.Planned), (run.TicketKey, run.RunType, run.PromptVersion, run.Executor, run.Status));
  }

  [Fact]
  public async Task RunAgain_WhenTheRunDidNotFail_ShouldBeRefusedWithTheReason()
  {
    await _demo.ApproveAsync("ACME-101");
    await _demo.PlanNowAsync("ACME-101", "v2");
    var id = (await GetAsync<RunListDto>("/api/runs")).Rows.Single().Run.Id;

    var response = await ReadAsync<PlanRunsResponse>(await PostAsync($"/api/runs/{id}/again"));

    Assert.False(response.Accepted);
    Assert.Contains(response.Problems, p => p.Contains("did not fail", StringComparison.Ordinal));
    Assert.Single((await GetAsync<RunListDto>("/api/runs")).Rows);
  }

  [Fact]
  public async Task Stop_WhenTheRunIsPlanned_ShouldEndItStoppedAndSayWho()
  {
    await _demo.ApproveAsync("ACME-101");
    await _demo.PlanNowAsync("ACME-101", "v2");
    var id = (await GetAsync<RunListDto>("/api/runs")).Rows.Single().Run.Id;

    var response = await PostAsync($"/api/runs/{id}/stop");

    Assert.Equal(System.Net.HttpStatusCode.NoContent, response.StatusCode);
    var run = await GetAsync<RunDetailDto>($"/api/runs/{id}");
    Assert.True(run.Ended);
    Assert.StartsWith("Not started: ", run.Summary);
  }

  [Fact]
  public async Task Stop_WhenTheRunHasEnded_ShouldBeAConflict()
  {
    await RunNightAsync();
    var id = (await GetAsync<RunListDto>("/api/runs")).Rows[0].Run.Id;

    var response = await PostAsync($"/api/runs/{id}/stop");

    Assert.Equal(System.Net.HttpStatusCode.Conflict, response.StatusCode);
  }

  [Fact]
  public async Task Stop_WhenThereIsNoSuchRun_ShouldBeNotFound()
  {
    var response = await PostAsync("/api/runs/999/stop");

    Assert.Equal(System.Net.HttpStatusCode.NotFound, response.StatusCode);
  }

  [Fact]
  public async Task RunAgain_WhenThereIsNoSuchRun_ShouldBeNotFound()
  {
    var response = await PostAsync("/api/runs/999/again");

    Assert.Equal(System.Net.HttpStatusCode.NotFound, response.StatusCode);
  }

  private async Task<Run> FailOneRunAsync(string key, string version)
  {
    await using var db = await _demo.Service<IDbContextFactory<FactoryDbContext>>().CreateDbContextAsync();
    var run = await db.Runs.SingleAsync(r => r.TicketKey == key && r.PromptVersion == version);
    run.Status = RunStatus.Failed;
    await db.SaveChangesAsync();
    return run;
  }

  private Task<HttpResponseMessage> PostAsync(string path)
  {
    var request = new HttpRequestMessage(HttpMethod.Post, path);
    request.Headers.Add(FactoryApi.RequestHeader, "1");
    return _demo.App.CreateClient().SendAsync(request);
  }

  private static async Task<T> ReadAsync<T>(HttpResponseMessage response)
  {
    Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
    return (await response.Content.ReadFromJsonAsync<T>(WebApiSteps.Json))!;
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
