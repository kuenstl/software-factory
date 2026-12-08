using System.Net.Http.Json;
using Factory.Tests.Acceptance.Steps;
using Factory.Tests.Support;
using Factory.Web.Api;

namespace Factory.Tests.Web;

/// <summary>REQ-019: the JSON API after a demo night, so the report and the review board have content.</summary>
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
  public async Task MorningReport_AfterANight_ShouldListEveryRunWithItsResult()
  {
    await RunNightAsync();

    var report = await GetAsync<MorningReportDto>("/api/morning-report");

    Assert.Equal(3, report.Rows.Count);
    var published = report.Rows.First(r => r.PullRequestId is not null);
    Assert.True(published.Verified);
    Assert.NotNull(published.Branch);
    Assert.True(published.Tokens > 0);
    var rejected = Assert.Single(report.Rows, r => r.Run.TicketKey == "ACME-102");
    Assert.NotEmpty(rejected.GuardFindings);
    Assert.Null(rejected.FailureCategory); // a rejection is explained by the guard findings
    Assert.Single(report.Experiments);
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
