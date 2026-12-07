using Bunit;
using Factory.Core.Domain;
using Factory.Persistence;
using Factory.Tests.Support;
using Factory.Web.Components.Pages;
using Microsoft.EntityFrameworkCore;

namespace Factory.Tests.Web.Pages;

/// <summary>REQ-006: the morning report page shows a night's runs, failures, scores and A/B results.</summary>
public sealed class MorningReportPageTests : IDisposable
{
  private readonly PageHarness _page = new();

  public void Dispose() => _page.Dispose();

  private IRenderedComponent<MorningReport> Open(string? night = null)
  {
    var report = _page.Bunit.Render<MorningReport>(p => p.Add(c => c.Night, night));
    report.WaitForAssertion(() => Assert.DoesNotContain("Loading…", report.Markup));
    return report;
  }

  [Fact]
  public void Open_WhenNothingRan_ShouldSayTheNightIsEmpty()
  {
    var report = Open();

    Assert.Contains("No runs in the night of", report.Markup);
  }

  [Fact]
  public void Open_WhenTheNightInTheAddressHasNoRuns_ShouldShowThatNight()
  {
    var report = Open("2026-01-02");

    Assert.Contains("No runs in the night of 2 Jan 2026", report.Markup);
  }

  [Fact]
  public async Task Open_AfterADemoNight_ShouldShowTheSummaryTheRejectionAndTheABWinner()
  {
    await _page.ApproveAsync("ACME-101", "ACME-102");
    await _page.PlanNowAsync("ACME-101", "v1", "v2");
    await _page.PlanNowAsync("ACME-102", "v2");
    await _page.TickAsync();
    await _page.TickAsync();

    var report = Open();

    Assert.Equal(3, report.FindAll("#report tbody tr").Count);
    Assert.Contains("1 rejected", report.Find("#summary").TextContent);
    Assert.Contains("adds a skip or ignore", report.Markup);
    Assert.Contains("Better: v2", report.Markup);
  }

  [Fact]
  public async Task Open_WhenANightHasStoppedRunsAndUnscoredVersions_ShouldSayStoppedNoWinnerAndSuggestImprovements()
  {
    var night = new DateOnly(2026, 11, 19);
    await using (var db = await _page.Service<IDbContextFactory<FactoryDbContext>>().CreateDbContextAsync())
    {
      Run RunOf(string version, RunStatus status, RunResult? result) => new()
      {
        TicketKey = "ACME-101",
        RunType = "implement-ticket",
        PromptVersion = version,
        Executor = "fake",
        Status = status,
        Night = night,
        ExperimentGroup = "ab-1",
        Result = result,
      };

      db.Runs.Add(RunOf("v1", RunStatus.Cancelled, new RunResult { Summary = "stopped", OpenQuestions = ["Which unit does the spec mean?"] }));
      db.Runs.Add(RunOf("v2", RunStatus.Failed, null));
      await db.SaveChangesAsync();
    }

    var report = Open("2026-11-19");

    Assert.Contains("1 stopped", report.Find("#summary").TextContent);
    Assert.Contains("No winner: no version could be scored", report.Markup);
    Assert.Contains("Which unit does the spec mean?", report.Find("#suggestions").TextContent);
  }
}
