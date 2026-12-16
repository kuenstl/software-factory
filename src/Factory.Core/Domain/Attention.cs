using Factory.Core.Execution;
using Factory.Core.Health;

namespace Factory.Core.Domain;

/// <summary>The four stages of the factory's workflow (REQ-016), in workflow order.</summary>
public enum Stage
{
  Refine = 1,
  Plan = 2,
  Implement = 3,
  Review = 4,
}

/// <summary>Why something waits for a person (REQ-016 AC2).</summary>
public enum AttentionKind
{
  FixConfiguration,

  /// <summary>A token that expires within 14 days or has expired (REQ-008 AC2).</summary>
  RenewToken,
  Refine,

  /// <summary>Two or more tickets without a refinement, folded into one item (REQ-016 AC2).</summary>
  ChooseTicket,
  ApproveSpec,

  /// <summary>An approved spec without a plan (REQ-034).</summary>
  WritePlan,

  /// <summary>A plan waiting for its review (REQ-034).</summary>
  ReviewPlan,

  /// <summary>An approved plan whose ticket has no run yet.</summary>
  PlanRun,

  /// <summary>A failed, rejected, cancelled or blocked run whose report nobody has read (REQ-016 AC7).</summary>
  ReadReport,
  DecideFindings,

  /// <summary>A run type whose runs keep ending over budget or timed out (REQ-016 AC9).</summary>
  CheckBudget,
}

/// <summary>One thing that waits for a person.</summary>
/// <param name="Stage">The workflow stage, or <c>null</c> for the factory configuration.</param>
/// <param name="Subject">What it is about: a ticket key, <c>run 7</c>, <c>PR #12</c> or <c>factory/</c>.</param>
/// <param name="Detail">One line of context, e.g. the ticket summary.</param>
/// <param name="Action">The action that clears it, e.g. <c>Approve spec</c>.</param>
/// <param name="TicketKey">The ticket it belongs to, when there is one; for <see cref="AttentionKind.ChooseTicket"/> the first of the folded tickets.</param>
/// <param name="RunId">The run it belongs to, when there is one.</param>
/// <param name="RefinementId">The refinement of a new feature without a ticket yet (REQ-037 AC10).</param>
public sealed record AttentionItem(
  AttentionKind Kind,
  Stage? Stage,
  string Subject,
  string Detail,
  string Action,
  string? TicketKey = null,
  int? RunId = null,
  int? RefinementId = null);

/// <summary>
/// Collects what waits for a person from the factory's records (REQ-016).
/// Pure: the caller loads the records, this decides.
/// </summary>
public static class Attention
{
  /// <summary>Roman numeral and name of a stage, as the navigation shows it.</summary>
  public static (string Numeral, string Name) Label(Stage stage) => stage switch
  {
    Stage.Refine => ("I", "Refine"),
    Stage.Plan => ("II", "Plan"),
    Stage.Implement => ("III", "Implementation"),
    Stage.Review => ("IV", "Review"),
    _ => throw new ArgumentOutOfRangeException(nameof(stage)),
  };

  /// <param name="runs">Runs with their <see cref="Run.Result"/> loaded.</param>
  /// <param name="configProblems">Problems of the factory configuration; 0 when it is valid.</param>
  /// <param name="plans">The implementation plans (REQ-034); none when left out.</param>
  /// <param name="tokens">The orchestrator's tokens with their expiry dates (REQ-008 AC2); none when left out.</param>
  /// <param name="today">The day the token expiry and the budget warnings are judged on; without it there are neither.</param>
  public static IReadOnlyList<AttentionItem> Collect(
    IEnumerable<Ticket> tickets,
    IEnumerable<Refinement> refinements,
    IEnumerable<Run> runs,
    IEnumerable<ReviewFinding> findings,
    int configProblems,
    IEnumerable<ImplementationPlan>? plans = null,
    IEnumerable<TokenExpiry>? tokens = null,
    DateOnly today = default)
  {
    var planOf = (plans ?? [])
      .GroupBy(p => p.RefinementId)
      .ToDictionary(g => g.Key, g => g.MaxBy(p => p.Id)!);
    var items = new List<AttentionItem>();
    if (configProblems > 0)
    {
      items.Add(new AttentionItem(
        AttentionKind.FixConfiguration, null, "factory/",
        configProblems == 1 ? "1 problem" : $"{configProblems} problems", "Fix factory/"));
    }

    foreach (var token in (tokens ?? []).Where(t => t.NeedsRenewal(today)).OrderBy(t => t.ExpiresOn).ThenBy(t => t.Secret, StringComparer.Ordinal))
    {
      items.Add(new AttentionItem(AttentionKind.RenewToken, null, token.Secret, ExpiryText(token, today), "Renew token"));
    }

    var runList = runs.ToList();
    items.AddRange(BudgetWarnings(runList, today));
    var refinementList = refinements.ToList();
    var latest = refinementList
      .Where(r => r.TicketKey.Length > 0)
      .GroupBy(r => r.TicketKey)
      .ToDictionary(g => g.Key, g => g.MaxBy(r => r.Id)!);

    var unrefined = new List<Ticket>();
    foreach (var ticket in tickets.OrderBy(t => t.Key, TicketKeyOrder.Instance))
    {
      if (!latest.TryGetValue(ticket.Key, out var refinement))
      {
        unrefined.Add(ticket);
      }
      else if (refinement.State == RefinementState.Drafted)
      {
        items.Add(new AttentionItem(AttentionKind.ApproveSpec, Stage.Refine, ticket.Key, ticket.Summary, "Approve spec", ticket.Key));
      }
      else if (refinement.State == RefinementState.Approved)
      {
        var plan = planOf.GetValueOrDefault(refinement.Id);
        if (plan is null)
        {
          items.Add(new AttentionItem(AttentionKind.WritePlan, Stage.Plan, ticket.Key, ticket.Summary, "Write plan", ticket.Key));
        }
        else if (plan.State == PlanState.Drafted)
        {
          items.Add(new AttentionItem(AttentionKind.ReviewPlan, Stage.Plan, ticket.Key, ticket.Summary, "Review plan", ticket.Key));
        }
        else if (runList.All(r => r.TicketKey != ticket.Key))
        {
          items.Add(new AttentionItem(AttentionKind.PlanRun, Stage.Plan, ticket.Key, ticket.Summary, "Start a run", ticket.Key));
        }
      }
    }

    // New features have no ticket until their approval creates one (REQ-037 AC10); "New" stands in for the key.
    foreach (var feature in refinementList.Where(r => r.NewFeature && r.TicketKey.Length == 0 && r.State != RefinementState.Approved).OrderBy(r => r.Id))
    {
      items.Add(feature.State == RefinementState.Drafted
        ? new AttentionItem(AttentionKind.ApproveSpec, Stage.Refine, "New", feature.FeatureLabel, "Approve spec", RefinementId: feature.Id)
        : new AttentionItem(AttentionKind.Refine, Stage.Refine, "New", feature.FeatureLabel, "Refine", RefinementId: feature.Id));
    }

    // The backlog is not a decision (REQ-016 AC2): one ticket keeps its own item, two or more fold into one,
    // after the refinements a person has started.
    if (unrefined.Count == 1)
    {
      var ticket = unrefined[0];
      items.Add(new AttentionItem(AttentionKind.Refine, Stage.Refine, ticket.Key, ticket.Summary, "Refine", ticket.Key));
    }
    else if (unrefined.Count > 1)
    {
      items.Add(new AttentionItem(AttentionKind.ChooseTicket, Stage.Refine, $"{unrefined.Count} tickets", BacklogText(unrefined), "Choose one", unrefined[0].Key));
    }

    foreach (var run in runList.Where(r => ReportWaits(r, runList)).OrderBy(r => r.Id))
    {
      var subject = run.TicketKey.Length > 0 ? run.TicketKey : $"run {run.Id}";
      items.Add(new AttentionItem(AttentionKind.ReadReport, Stage.Implement, subject, ReportText(run), "Read the report", run.TicketKey, run.Id));
    }

    foreach (var pullRequest in findings
      .Where(f => f.Status == FindingStatus.Open)
      .GroupBy(f => (f.ProjectKey, f.RepositorySlug, f.PullRequestId))
      .OrderBy(g => g.Key.PullRequestId))
    {
      var count = pullRequest.Count();
      items.Add(new AttentionItem(
        AttentionKind.DecideFindings, Stage.Review, $"PR #{pullRequest.Key.PullRequestId}",
        $"{pullRequest.Key.ProjectKey}/{pullRequest.Key.RepositorySlug}",
        count == 1 ? "Decide on 1 finding" : $"Decide on {count} findings"));
    }

    // Configuration and tokens first, then stage I to IV. OrderBy is stable, so items keep
    // their key or id order within a stage (REQ-016 AC3).
    return items.OrderBy(i => i.Stage is null ? 0 : (int)i.Stage.Value).ToList();
  }

  /// <summary>Items per stage, every stage present (REQ-016 AC4).</summary>
  public static IReadOnlyDictionary<Stage, int> CountByStage(IEnumerable<AttentionItem> items)
  {
    var counts = Enum.GetValues<Stage>().ToDictionary(s => s, _ => 0);
    foreach (var item in items.Where(i => i.Stage is not null))
    {
      counts[item.Stage!.Value]++;
    }

    return counts;
  }

  /// <summary>How many runs of a run type must end over budget or timed out within <see cref="BudgetWarningDays"/> to warn (REQ-016 AC9).</summary>
  public const int BudgetWarningRuns = 3;

  /// <summary>The days a run that ended over budget or timed out counts towards a warning, today included.</summary>
  public const int BudgetWarningDays = 7;

  /// <summary>
  /// One item per run type of which <see cref="BudgetWarningRuns"/> or more runs ended over budget or timed out in
  /// the last <see cref="BudgetWarningDays"/> days (REQ-016 AC9), by run type. It goes when those runs are older.
  /// </summary>
  private static IEnumerable<AttentionItem> BudgetWarnings(IReadOnlyList<Run> runs, DateOnly today)
  {
    if (today == default)
    {
      return [];
    }

    var from = today.AddDays(1 - BudgetWarningDays);
    return runs
      .Where(r => r.FinishedAt is { } ended && DateOnly.FromDateTime(ended.LocalDateTime) >= from)
      .GroupBy(r => r.RunType, StringComparer.Ordinal)
      .Select(g => (RunType: g.Key, Ended: g.Count(), Over: g.Count(r => r.Result?.Status is ExecutionStatus.BudgetExceeded or ExecutionStatus.TimedOut)))
      .Where(g => g.Over >= BudgetWarningRuns)
      .OrderBy(g => g.RunType, StringComparer.Ordinal)
      .Select(g => new AttentionItem(
        AttentionKind.CheckBudget, null, g.RunType,
        $"{g.Over} of {g.Ended} runs in the last {BudgetWarningDays} days ended over budget or timed out", "Check the budget"));
  }

  /// <summary>E.g. "Jira · expires in 3 days (2027-03-01)" or "Jira · expired on 2027-03-01".</summary>
  private static string ExpiryText(TokenExpiry token, DateOnly today)
  {
    var date = token.ExpiresOn!.Value.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
    var days = token.DaysLeft(today)!.Value;
    var when = days switch
    {
      < 0 => $"expired on {date}",
      0 => $"expires today ({date})",
      1 => $"expires tomorrow ({date})",
      _ => $"expires in {days} days ({date})",
    };
    return $"{token.For} · {when}";
  }

  /// <summary>
  /// Whether the run's report has something a person should read (it failed, was rejected or cancelled, or is
  /// blocked with open questions) and nobody has marked it as read yet (REQ-016 AC7).
  /// </summary>
  public static bool ReportUnread(Run run) =>
    run.ReportReadAt is null
    && (run.Status is RunStatus.Failed or RunStatus.Rejected or RunStatus.Cancelled || run.Result?.Status == ExecutionStatus.Blocked);

  /// <summary>An unread report waits unless a later run of the same ticket and run type replaced it (REQ-016 AC7).</summary>
  private static bool ReportWaits(Run run, IReadOnlyList<Run> runs) =>
    ReportUnread(run) && !runs.Any(r => r.Id > run.Id && r.TicketKey == run.TicketKey && r.RunType == run.RunType);

  /// <summary>E.g. "Run 7 failed" or "Run 7 is blocked with open questions".</summary>
  private static string ReportText(Run run) =>
    run.Result?.Status == ExecutionStatus.Blocked ? $"Run {run.Id} is blocked with open questions"
    : run.Status == RunStatus.Cancelled ? $"Run {run.Id} was cancelled"
    : run.Status == RunStatus.Rejected ? $"Run {run.Id} was rejected by the patch guard"
    : $"Run {run.Id} failed";

  /// <summary>E.g. "Not refined yet: ACME-101, ACME-102, ACME-103 and 5 more".</summary>
  private static string BacklogText(IReadOnlyList<Ticket> tickets)
  {
    const int shown = 3;
    var keys = string.Join(", ", tickets.Take(shown).Select(t => t.Key));
    return tickets.Count > shown ? $"Not refined yet: {keys} and {tickets.Count - shown} more" : $"Not refined yet: {keys}";
  }

  // ACME-9 before ACME-10: project, then number.
  private sealed class TicketKeyOrder : IComparer<string>
  {
    public static readonly TicketKeyOrder Instance = new();

    public int Compare(string? x, string? y)
    {
      var (px, nx) = Split(x ?? "");
      var (py, ny) = Split(y ?? "");
      var byProject = string.CompareOrdinal(px, py);
      return byProject != 0 ? byProject : nx.CompareTo(ny);
    }

    private static (string, long) Split(string key)
    {
      var dash = key.LastIndexOf('-');
      return dash > 0 && long.TryParse(key[(dash + 1)..], out var n) ? (key[..dash], n) : (key, 0);
    }
  }
}
