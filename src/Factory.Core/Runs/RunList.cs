using Factory.Core.Domain;
using Factory.Core.Execution;
using Factory.Core.Guard;

namespace Factory.Core.Runs;

/// <summary>A run with its result, as the Implementation page and the metrics show it.</summary>
/// <param name="TokenBudget">The token limit of the run's type as <c>factory/</c> sets it now; <c>null</c> without one (REQ-006 AC3).</param>
public sealed record ReportRow(Run Run, RunResult? Result, FailureCategory? Category, int? TokenBudget = null)
{
  /// <summary>How the run stopped (REQ-006 AC3); <c>null</c> while it is planned or running.</summary>
  public string? StopReason => RunList.StopReason(Run.Status, Result?.Status);

  /// <summary>The tokens of all context sources; <c>null</c> without a result.</summary>
  public long? Tokens => Result?.TokenUsage.Sum(t => t.Tokens);

  /// <summary>The diff size: lines the patch adds and removes (REQ-035 AC6); <c>null</c> without a result.</summary>
  public int? ChangedLines => Result is null ? null : UnifiedDiff.Parse(Result.Patch).Sum(f => f.Added.Count + f.Removed.Count);
}

/// <summary>The latest runs, newest first (REQ-006).</summary>
/// <param name="Older">The <c>from</c> that adds the next <see cref="RunList.Latest"/> older runs (REQ-006 AC1); <c>null</c> when there are none.</param>
public sealed record RunListData(IReadOnlyList<ReportRow> Rows, int? Older = null)
{
  public int Count(RunStatus status) => Rows.Count(r => r.Run.Status == status);
}

/// <summary>Builds the Implementation page's list of the latest runs (REQ-006). Pure.</summary>
public static class RunList
{
  /// <summary>How many runs the page lists (REQ-006 AC1).</summary>
  public const int Latest = 50;

  /// <param name="tokenBudgets">The token limit per run type, as <c>factory/</c> sets it now (REQ-006 AC3).</param>
  /// <param name="limit">How many runs to keep, newest first.</param>
  public static RunListData Build(IEnumerable<Run> runs, IReadOnlyDictionary<string, int?>? tokenBudgets = null, int limit = Latest) =>
    new(runs
      .OrderByDescending(r => r.Id)
      .Take(limit)
      .Select(r => Row(r, tokenBudgets))
      .ToList());

  /// <summary>One run as a row, with the budget of its run type when one is given.</summary>
  public static ReportRow Row(Run run, IReadOnlyDictionary<string, int?>? tokenBudgets = null) =>
    new(run, run.Result, run.Result?.FailureCategory, tokenBudgets?.GetValueOrDefault(run.RunType));

  /// <summary>How a run stopped, in words (REQ-006 business rules); <c>null</c> while it is planned or running.</summary>
  public static string? StopReason(RunStatus status, ExecutionStatus? execution) => status switch
  {
    RunStatus.Planned or RunStatus.Running => null,
    RunStatus.Rejected => "rejected by the patch guard",
    RunStatus.Cancelled => "stopped",
    _ => execution switch
    {
      ExecutionStatus.Succeeded => "finished",
      ExecutionStatus.TimedOut => "timed out",
      ExecutionStatus.BudgetExceeded => "over budget",
      ExecutionStatus.Blocked => "blocked with open questions",
      _ => "failed",
    },
  };
}
