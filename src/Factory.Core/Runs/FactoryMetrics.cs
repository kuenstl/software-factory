using System.Text.RegularExpressions;
using Factory.Core.Domain;
using Factory.Core.Execution;

namespace Factory.Core.Runs;

/// <summary>A rate as a count and its base, e.g. 4 of 5 (REQ-035 AC7).</summary>
public sealed record Ratio(int Count, int Of)
{
  /// <summary>The share between 0 and 1; <c>null</c> without a base, never 0.</summary>
  public double? Share => Of == 0 ? null : (double)Count / Of;
}

/// <summary>Lead time, flow efficiency and review time, with the rework rate as their quality partner (REQ-035 AC2).</summary>
/// <param name="Runs">The finished runs with a flow from refinement on (REQ-023).</param>
/// <param name="MedianLead">The median lead time of those flows; <c>null</c> without one.</param>
/// <param name="Work">The working time of all flows; with <paramref name="Lead"/> the flow efficiency.</param>
/// <param name="Lead">The lead time of all flows.</param>
/// <param name="MedianReview">The median time from a finished run to its AI review; <c>null</c> without a review.</param>
/// <param name="Rework">Tickets that needed more than one implementing run, of the tickets with one.</param>
public sealed record LeadTimeMetrics(int Runs, TimeSpan? MedianLead, TimeSpan Work, TimeSpan Lead, int ReviewedRuns, TimeSpan? MedianReview, Ratio Rework)
{
  /// <summary>Work ÷ lead time; <c>null</c> without lead time.</summary>
  public double? FlowEfficiency => Lead > TimeSpan.Zero ? Work / Lead : null;
}

/// <summary>Runs without human help, with their quality partners (REQ-035 AC3).</summary>
/// <param name="Causes">The runs per cause category, in the category's order; categories without a run are left out.</param>
public sealed record AutonomyMetrics(Ratio WithoutHelp, Ratio ScenariosPassed, Ratio Rejected, IReadOnlyList<CauseCount> Causes);

/// <summary>How many runs went wrong for one cause (REQ-006 business rules).</summary>
public sealed record CauseCount(FailureCategory Category, int Runs);

/// <summary>Tokens spent, with the runs over budget as their quality partner (REQ-035 AC4).</summary>
/// <param name="MedianPerRun">The median tokens of the ended runs with a result; <c>null</c> without one.</param>
/// <param name="PerPullRequest">All tokens ÷ runs that opened a pull request; <c>null</c> without a pull request.</param>
public sealed record CostMetrics(long Tokens, long? MedianPerRun, int PullRequests, long? PerPullRequest, Ratio OverBudget);

/// <summary>The pass rate of one gate, at the station it guards (REQ-035 AC5).</summary>
public sealed record GateResult(string Name, Station Station, Ratio Passed);

/// <summary>Two or more prompt versions of one ticket, side by side (REQ-035 AC6).</summary>
/// <param name="Better">The run with the higher scenario score, then fewer tokens; <c>null</c> while a run has not ended or when no run could be scored.</param>
/// <param name="Waiting">Runs of the group that have not ended yet; the better run is named only when this is 0.</param>
public sealed record Experiment(string Group, string TicketKey, IReadOnlyList<ReportRow> Runs, ReportRow? Better, int Waiting);

/// <summary>An open question turned into a suggested improvement (REQ-035 AC6).</summary>
public sealed record Suggestion(string TicketKey, int RunId, string Question, string Target);

/// <summary>An item a report-level run found, e.g. tech debt: a candidate for a new ticket (REQ-025 AC4).</summary>
public sealed record Finding(string TicketKey, int RunId, string RunType, string Text);

/// <summary>The factory's metrics over all stored runs (REQ-035).</summary>
/// <param name="EndedRuns">Runs that succeeded, failed, were rejected or stopped.</param>
/// <param name="Noise">Dismissed findings of the AI review, of the decided ones.</param>
/// <param name="CommentsActedOn">Posted findings of the AI review that were acted on, of the posted ones (REQ-035 AC10).</param>
public sealed record MetricsData(
  int EndedRuns,
  LeadTimeMetrics LeadTime,
  AutonomyMetrics Autonomy,
  CostMetrics Cost,
  IReadOnlyList<GateResult> Gates,
  Ratio Noise,
  IReadOnlyList<Experiment> Experiments,
  IReadOnlyList<Finding> Findings,
  IReadOnlyList<Suggestion> Suggestions,
  Ratio CommentsActedOn);

/// <summary>
/// Team metrics of the factory (REQ-035): every speed number with a quality partner, from what
/// the factory already stores (ADR-0043). Pure.
/// </summary>
public static partial class FactoryMetrics
{
  /// <param name="runs">All runs with their results.</param>
  /// <param name="refinements">The refinements the runs were planned from (lead time, REQ-023).</param>
  /// <param name="reviews">The AI reviews of the runs' pull requests.</param>
  /// <param name="findings">The findings of those reviews.</param>
  /// <param name="reportRunTypes">Run types at autonomy <c>report</c> (REQ-024): their open questions are findings, and they implement nothing.</param>
  public static MetricsData Build(
    IEnumerable<Run> runs,
    IEnumerable<Domain.Refinement> refinements,
    IEnumerable<PullRequestReview> reviews,
    IEnumerable<ReviewFinding> findings,
    IReadOnlySet<string>? reportRunTypes = null)
  {
    reportRunTypes ??= new HashSet<string>();
    var all = runs.OrderByDescending(r => r.Id).ToList();
    var ended = all.Where(IsEnded).ToList();
    var reviewList = reviews.ToList();
    var findingList = findings.ToList();

    return new MetricsData(
      ended.Count,
      LeadTime(all, refinements, reviewList, ended, reportRunTypes),
      Autonomy(ended),
      Cost(ended),
      Gates(ended, reviewList, findingList),
      new Ratio(findingList.Count(f => f.Status == FindingStatus.Dismissed), findingList.Count(f => f.Status != FindingStatus.Open)),
      Experiments(all),
      all.Where(r => r.Result is not null && r.Status == RunStatus.Succeeded && reportRunTypes.Contains(r.RunType))
        .SelectMany(r => r.Result!.OpenQuestions.Select(q => new Finding(r.TicketKey, r.Id, r.RunType, q)))
        .ToList(),
      all.Where(r => r.Result is not null && !reportRunTypes.Contains(r.RunType))
        .SelectMany(r => r.Result!.OpenQuestions.Select(q => new Suggestion(r.TicketKey, r.Id, q, TargetOf(q))))
        .ToList(),
      CommentsActedOn(all, findingList));
  }

  /// <summary>
  /// Posted findings acted on ÷ posted findings (REQ-035 AC10, ADR-h9xg): a later review found their lines changed, or a
  /// review fix run that took them succeeded.
  /// </summary>
  public static Ratio CommentsActedOn(IEnumerable<Run> runs, IReadOnlyList<ReviewFinding> findings)
  {
    var pushedFixes = runs.Where(r => r.FixOfRunId is not null && r.Status == RunStatus.Succeeded).Select(r => r.Id).ToHashSet();
    var posted = findings.Where(f => f.Status == FindingStatus.Posted).ToList();
    return new Ratio(posted.Count(f => f.ActedOnAt is not null || f.FixRunId is { } fix && pushedFixes.Contains(fix)), posted.Count);
  }

  /// <summary>Whether a run has ended: succeeded, failed, rejected or stopped (REQ-035 business rules).</summary>
  public static bool IsEnded(Run run) => run.Status is RunStatus.Succeeded or RunStatus.Failed or RunStatus.Rejected or RunStatus.Cancelled;

  /// <summary>Where an open question points: AGENTS.md or a skill, the spec, or the prompt (REQ-035 business rule).</summary>
  public static string TargetOf(string question) =>
    RepositoryWords().IsMatch(question) ? "AGENTS.md or a skill"
    : BehaviourWords().IsMatch(question) ? "the spec"
    : "the prompt";

  private static LeadTimeMetrics LeadTime(
    IReadOnlyList<Run> all, IEnumerable<Domain.Refinement> refinements, IReadOnlyList<PullRequestReview> reviews, IReadOnlyList<Run> ended, IReadOnlySet<string> reportRunTypes)
  {
    var flows = StationTimes.Build(all, refinements, reviews).Flows;
    var spans = flows.SelectMany(f => f.Stations).ToList();
    var reviewSpans = spans.Where(s => s.Station == Station.Review).Select(s => s.Lead).ToList();

    // Rework: an experiment group counts as one attempt, so an A/B pair is not rework.
    var attempts = ended
      .Where(r => !reportRunTypes.Contains(r.RunType))
      .GroupBy(r => r.TicketKey)
      .Select(g => g.Select(r => r.ExperimentGroup ?? $"run {r.Id}").Distinct().Count())
      .ToList();

    return new LeadTimeMetrics(
      flows.Count,
      flows.Count == 0 ? null : StationTimes.Median(flows.Select(f => f.Lead)),
      spans.Aggregate(TimeSpan.Zero, (sum, s) => sum + s.Work),
      spans.Aggregate(TimeSpan.Zero, (sum, s) => sum + s.Lead),
      reviewSpans.Count,
      reviewSpans.Count == 0 ? null : StationTimes.Median(reviewSpans),
      new Ratio(attempts.Count(n => n > 1), attempts.Count));
  }

  private static AutonomyMetrics Autonomy(IReadOnlyList<Run> ended)
  {
    var scored = ended.Where(r => r.Result?.ScenariosTotal is > 0).Select(r => r.Result!).ToList();
    var causes = ended
      .Where(r => r.Result?.FailureCategory is not null)
      .GroupBy(r => r.Result!.FailureCategory!.Value)
      .OrderBy(g => g.Key)
      .Select(g => new CauseCount(g.Key, g.Count()))
      .ToList();
    return new AutonomyMetrics(
      new Ratio(ended.Count(r => r.Status == RunStatus.Succeeded), ended.Count),
      new Ratio(scored.Sum(r => r.ScenariosPassed ?? 0), scored.Sum(r => r.ScenariosTotal!.Value)),
      new Ratio(ended.Count(r => r.Status == RunStatus.Rejected), ended.Count),
      causes);
  }

  private static CostMetrics Cost(IReadOnlyList<Run> ended)
  {
    var tokens = ended.Where(r => r.Result is not null).Select(r => r.Result!.TokenUsage.Sum(t => t.Tokens)).Order().ToList();
    var total = tokens.Sum();
    var pullRequests = ended.Count(r => r.Result?.PullRequestId is not null);
    return new CostMetrics(
      total,
      tokens.Count == 0 ? null : tokens[(tokens.Count - 1) / 2],
      pullRequests,
      pullRequests == 0 ? null : total / pullRequests,
      new Ratio(ended.Count(r => r.Result?.Status == ExecutionStatus.BudgetExceeded), ended.Count));
  }

  /// <summary>The gates in the order a run meets them (REQ-035 business rules).</summary>
  private static List<GateResult> Gates(IReadOnlyList<Run> ended, IReadOnlyList<PullRequestReview> reviews, IReadOnlyList<ReviewFinding> findings)
  {
    var guarded = ended.Where(r => r.Status is RunStatus.Succeeded or RunStatus.Rejected
      || (r.Status == RunStatus.Failed && r.Result?.Status == ExecutionStatus.Succeeded)).ToList();
    var verified = ended.Where(r => r.Result?.Verified == true).Select(r => r.Result!).ToList();
    var scored = ended.Where(r => r.Result?.ScenariosTotal is > 0).Select(r => r.Result!).ToList();
    var reviewed = reviews.Select(r => (r.ProjectKey, r.RepositorySlug, r.PullRequestId)).Distinct().ToList();
    var blocking = findings
      .Where(f => f.Severity >= FindingSeverity.Major && f.Status != FindingStatus.Dismissed)
      .Select(f => (f.ProjectKey, f.RepositorySlug, f.PullRequestId))
      .ToHashSet();

    return
    [
      new("Patch guard", Station.Implementation, new Ratio(guarded.Count(r => r.Status != RunStatus.Rejected), guarded.Count)),
      new("Tests", Station.Verification, new Ratio(verified.Count(r => r.TestsFailed == 0), verified.Count)),
      new("Hidden scenarios", Station.Verification, new Ratio(scored.Count(r => r.ScenariosPassed == r.ScenariosTotal), scored.Count)),
      new("AI review", Station.Review, new Ratio(reviewed.Count(pr => !blocking.Contains(pr)), reviewed.Count)),
    ];
  }

  private static List<Experiment> Experiments(IReadOnlyList<Run> newestFirst) =>
    newestFirst
      .Where(r => r.ExperimentGroup is not null)
      .GroupBy(r => r.ExperimentGroup!)
      .Select(g =>
      {
        var rows = g.OrderBy(r => r.Id).Select(r => RunList.Row(r)).ToList();
        // A winner named while a version still runs could change once it ends (REQ-035 AC6).
        var waiting = rows.Count(r => !IsEnded(r.Run));
        return new Experiment(g.Key, rows[0].Run.TicketKey, rows, waiting == 0 ? Better(rows) : null, waiting);
      })
      .ToList();

  private static ReportRow? Better(IReadOnlyList<ReportRow> runs) =>
    runs.Where(r => r.Run.Status == RunStatus.Succeeded && r.Result?.ScenariosTotal is > 0)
      .OrderByDescending(r => (double)r.Result!.ScenariosPassed!.Value / r.Result.ScenariosTotal!.Value)
      .ThenBy(r => r.Tokens)
      .FirstOrDefault();

  [GeneratedRegex(@"\b(file|folder|build|test project|command|compile|dependency|package|AGENTS\.md|\.cs\b|\.csproj)", RegexOptions.IgnoreCase)]
  private static partial Regex RepositoryWords();

  [GeneratedRegex(@"\b(should|expected|which|when|what happens|is it|does it)\b", RegexOptions.IgnoreCase)]
  private static partial Regex BehaviourWords();
}
