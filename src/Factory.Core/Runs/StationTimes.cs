using Factory.Core.Domain;

namespace Factory.Core.Runs;

/// <summary>The stations a ticket passes through the factory (REQ-023), in order.</summary>
public enum Station
{
  Refinement,
  Planning,
  Implementation,
  Verification,
  Review,
}

/// <summary>
/// The time one run spent at one station: <see cref="Wait"/> before the station started working
/// on it, <see cref="Work"/> while it did (REQ-023 AC2).
/// </summary>
public sealed record StationSpan(Station Station, TimeSpan Wait, TimeSpan Work)
{
  public TimeSpan Lead => Wait + Work;
}

/// <summary>One finished run, from the start of its refinement to its review.</summary>
public sealed record TicketFlow(string TicketKey, int RunId, string RunType, IReadOnlyList<StationSpan> Stations)
{
  public TimeSpan Lead => Stations.Aggregate(TimeSpan.Zero, (sum, s) => sum + s.Lead);
}

/// <summary>The median wait and work of one station across the flows that reached it.</summary>
public sealed record StationSummary(Station Station, int Runs, TimeSpan MedianWait, TimeSpan MedianWork)
{
  public TimeSpan MedianLead => MedianWait + MedianWork;
}

/// <param name="Bottleneck">The station with the longest median lead time; <c>null</c> without flows.</param>
public sealed record StationReport(IReadOnlyList<TicketFlow> Flows, IReadOnlyList<StationSummary> Stations, Station? Bottleneck);

/// <summary>
/// Time per station and the bottleneck (REQ-023), derived from the timestamps the factory already
/// stores (ADR-0023). Pure.
/// </summary>
public static class StationTimes
{
  /// <param name="runs">Runs with their results; unfinished runs and runs without a refinement are skipped.</param>
  /// <param name="refinements">The refinements the runs were planned from.</param>
  /// <param name="reviews">The reviews of the runs' pull requests.</param>
  public static StationReport Build(IEnumerable<Run> runs, IEnumerable<Domain.Refinement> refinements, IEnumerable<PullRequestReview> reviews)
  {
    var refinementById = refinements.ToDictionary(r => r.Id);
    var reviewByRun = reviews.Where(r => r.RunId is not null).GroupBy(r => r.RunId!.Value).ToDictionary(g => g.Key, g => g.Max(r => r.ReviewedAt));
    var flows = runs
      .Where(r => r.StartedAt is not null && r.FinishedAt is not null && r.Result is not null)
      .Where(r => r.RefinementId is { } id && refinementById.TryGetValue(id, out var refinement) && refinement.ApprovedAt is not null)
      .OrderBy(r => r.Id)
      .Select(r => FlowOf(r, refinementById[r.RefinementId!.Value], reviewByRun.TryGetValue(r.Id, out var at) ? at : null))
      .ToList();

    var stations = Enum.GetValues<Station>()
      .Select(station => (station, spans: flows.SelectMany(f => f.Stations).Where(s => s.Station == station).ToList()))
      .Where(x => x.spans.Count > 0)
      .Select(x => new StationSummary(x.station, x.spans.Count, Median(x.spans.Select(s => s.Wait)), Median(x.spans.Select(s => s.Work))))
      .ToList();
    var bottleneck = stations.Count == 0 ? (Station?)null : stations.MaxBy(s => s.MedianLead)!.Station;
    return new StationReport(flows, stations, bottleneck);
  }

  /// <summary>
  /// Refinement: chat start to approval. Planning: approval to the run being planned (all waiting).
  /// Implementation: planned to started (waiting for the night or a slot), then the executor's own
  /// duration. Verification: the rest of the run (guard, verification, publishing). Review: run
  /// finished to the AI review, when there is one (REQ-023 AC1).
  /// </summary>
  private static TicketFlow FlowOf(Run run, Domain.Refinement refinement, DateTimeOffset? reviewedAt)
  {
    var executor = run.Result!.Duration;
    var inRun = run.FinishedAt!.Value - run.StartedAt!.Value;
    var spans = new List<StationSpan>
    {
      new(Station.Refinement, TimeSpan.Zero, NotNegative(refinement.ApprovedAt!.Value - refinement.CreatedAt)),
      new(Station.Planning, NotNegative(run.CreatedAt - refinement.ApprovedAt.Value), TimeSpan.Zero),
      new(Station.Implementation, NotNegative(run.StartedAt.Value - run.CreatedAt), Min(executor, NotNegative(inRun))),
      new(Station.Verification, TimeSpan.Zero, NotNegative(inRun - executor)),
    };
    if (reviewedAt is { } at)
    {
      spans.Add(new(Station.Review, TimeSpan.Zero, NotNegative(at - run.FinishedAt.Value)));
    }

    return new TicketFlow(run.TicketKey, run.Id, run.RunType, spans);
  }

  /// <summary>The median; the lower middle value of an even count, so it is always a measured time.</summary>
  public static TimeSpan Median(IEnumerable<TimeSpan> values)
  {
    var sorted = values.Order().ToList();
    return sorted.Count == 0 ? TimeSpan.Zero : sorted[(sorted.Count - 1) / 2];
  }

  /// <summary>Durations as the page shows them: "45 s", "12 min", "3 h 20 min", "2 d 4 h".</summary>
  public static string Format(TimeSpan span) => span switch
  {
    { TotalMinutes: < 1 } => $"{(int)span.TotalSeconds} s",
    { TotalHours: < 1 } => $"{(int)span.TotalMinutes} min",
    { TotalDays: < 1 } => span.Minutes == 0 ? $"{(int)span.TotalHours} h" : $"{(int)span.TotalHours} h {span.Minutes} min",
    _ => span.Hours == 0 ? $"{(int)span.TotalDays} d" : $"{(int)span.TotalDays} d {span.Hours} h",
  };

  private static TimeSpan NotNegative(TimeSpan span) => span < TimeSpan.Zero ? TimeSpan.Zero : span;

  private static TimeSpan Min(TimeSpan a, TimeSpan b) => a < b ? a : b;
}
