using Factory.Core.Domain;
using Factory.Core.Runs;

namespace Factory.Tests.Runs;

/// <summary>REQ-023: time per station from stored timestamps.</summary>
public class StationTimesTests
{
  private static readonly DateTimeOffset Monday = new(2026, 11, 23, 9, 0, 0, TimeSpan.Zero);

  private static Refinement Refinement(int id, TimeSpan chat) => new() { Id = id, TicketKey = "ACME-101", CreatedAt = Monday, ApprovedAt = Monday + chat };

  /// <summary>A run planned <paramref name="planned"/> after approval, started <paramref name="waited"/> later, running <paramref name="inRun"/> of which the executor took <paramref name="executor"/>.</summary>
  private static Run Run(int id, Refinement refinement, TimeSpan planned, TimeSpan waited, TimeSpan inRun, TimeSpan executor)
  {
    var created = refinement.ApprovedAt!.Value + planned;
    return new Run
    {
      Id = id,
      TicketKey = refinement.TicketKey,
      RefinementId = refinement.Id,
      RunType = "implement-ticket",
      Status = RunStatus.Succeeded,
      CreatedAt = created,
      StartedAt = created + waited,
      FinishedAt = created + waited + inRun,
      Result = new RunResult { Duration = executor },
    };
  }

  [Fact]
  public void Build_WhenARunFinished_ShouldSplitItsTimeIntoStations()
  {
    var refinement = Refinement(1, TimeSpan.FromMinutes(40));
    var run = Run(7, refinement, TimeSpan.FromHours(2), TimeSpan.FromHours(10), TimeSpan.FromMinutes(30), TimeSpan.FromMinutes(20));
    var review = new PullRequestReview { RunId = 7, ReviewedAt = run.FinishedAt!.Value + TimeSpan.FromMinutes(3) };

    var flow = Assert.Single(StationTimes.Build([run], [refinement], [review]).Flows);

    Assert.Equal(
      [
        new StationSpan(Station.Refinement, TimeSpan.Zero, TimeSpan.FromMinutes(40)),
        new StationSpan(Station.Planning, TimeSpan.FromHours(2), TimeSpan.Zero),
        new StationSpan(Station.Implementation, TimeSpan.FromHours(10), TimeSpan.FromMinutes(20)),
        new StationSpan(Station.Verification, TimeSpan.Zero, TimeSpan.FromMinutes(10)),
        new StationSpan(Station.Review, TimeSpan.Zero, TimeSpan.FromMinutes(3)),
      ],
      flow.Stations);
    Assert.Equal(TimeSpan.FromMinutes(40 + 120 + 600 + 20 + 10 + 3), flow.Lead);
  }

  [Fact]
  public void Build_WhenARunIsNotFinishedOrHasNoApprovedRefinement_ShouldLeaveItOut()
  {
    var approved = Refinement(1, TimeSpan.FromMinutes(5));
    var draft = new Refinement { Id = 2, TicketKey = "ACME-102", CreatedAt = Monday };
    var running = Run(1, approved, TimeSpan.Zero, TimeSpan.Zero, TimeSpan.Zero, TimeSpan.Zero);
    running.FinishedAt = null;
    var fromDraft = Run(2, approved, TimeSpan.Zero, TimeSpan.Zero, TimeSpan.Zero, TimeSpan.Zero);
    fromDraft.RefinementId = draft.Id;

    Assert.Empty(StationTimes.Build([running, fromDraft], [approved, draft], []).Flows);
  }

  [Fact]
  public void Build_WhenThereIsNoReview_ShouldLeaveOutTheReviewStation()
  {
    var refinement = Refinement(1, TimeSpan.FromMinutes(5));
    var run = Run(1, refinement, TimeSpan.Zero, TimeSpan.Zero, TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(1));

    var report = StationTimes.Build([run], [refinement], []);

    Assert.DoesNotContain(report.Flows[0].Stations, s => s.Station == Station.Review);
    Assert.DoesNotContain(report.Stations, s => s.Station == Station.Review);
  }

  [Fact]
  public void Build_WhenRunsDiffer_ShouldNameTheStationWithTheLongestMedianLeadAsBottleneck()
  {
    var quick = Refinement(1, TimeSpan.FromMinutes(10));
    var slow = Refinement(2, TimeSpan.FromDays(3));
    var other = Refinement(3, TimeSpan.FromMinutes(20));
    var runs = new[]
    {
      Run(1, quick, TimeSpan.FromHours(1), TimeSpan.FromHours(5), TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(8)),
      Run(2, slow, TimeSpan.FromHours(1), TimeSpan.FromHours(5), TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(8)),
      Run(3, other, TimeSpan.FromHours(1), TimeSpan.FromHours(5), TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(8)),
    };

    var report = StationTimes.Build(runs, [quick, slow, other], []);

    // One slow refinement does not outweigh five hours of waiting for the night in every run.
    Assert.Equal(Station.Implementation, report.Bottleneck);
    Assert.Equal(TimeSpan.FromMinutes(20), report.Stations.Single(s => s.Station == Station.Refinement).MedianWork);
  }

  [Fact]
  public void Build_WhenNothingFinished_ShouldHaveNoBottleneck() =>
    Assert.Null(StationTimes.Build([], [], []).Bottleneck);

  [Fact]
  public void Build_WhenTheExecutorReportsMoreThanTheRunTook_ShouldNotCountNegativeVerification()
  {
    var refinement = Refinement(1, TimeSpan.FromMinutes(5));
    var run = Run(1, refinement, TimeSpan.Zero, TimeSpan.Zero, TimeSpan.FromMinutes(2), TimeSpan.FromMinutes(7));

    var stations = StationTimes.Build([run], [refinement], []).Flows[0].Stations;

    Assert.Equal(
      (TimeSpan.FromMinutes(2), TimeSpan.Zero),
      (stations.Single(s => s.Station == Station.Implementation).Work, stations.Single(s => s.Station == Station.Verification).Work));
  }

  [Theory]
  [InlineData(new[] { 3, 1, 2 }, 2)]
  [InlineData(new[] { 4, 1, 3, 2 }, 2)]
  public void Median_WhenGivenValues_ShouldReturnTheLowerMiddleOne(int[] minutes, int median) =>
    Assert.Equal(TimeSpan.FromMinutes(median), StationTimes.Median(minutes.Select(m => TimeSpan.FromMinutes(m))));

  [Theory]
  [InlineData(45, "45 s")]
  [InlineData(12 * 60, "12 min")]
  [InlineData(3 * 3600, "3 h")]
  [InlineData(3 * 3600 + 20 * 60, "3 h 20 min")]
  [InlineData(2 * 86400 + 4 * 3600, "2 d 4 h")]
  public void Format_WhenGivenADuration_ShouldUseTheLargestUnits(int seconds, string text) =>
    Assert.Equal(text, StationTimes.Format(TimeSpan.FromSeconds(seconds)));
}
