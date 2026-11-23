namespace Factory.Core.TaskLoop;

/// <summary>What happens to a task after its last allowed review (REQ-017 AC6).</summary>
public enum TaskOutcome
{
  /// <summary>Spec compliant, no critical or important finding.</summary>
  Clean,

  /// <summary>Only important findings are open: they are parked as open questions and the loop goes on.</summary>
  Parked,

  /// <summary>A critical finding is open or the spec verdict is "not compliant": the run fails.</summary>
  Failed,
}

/// <summary>The task loop's rules and ledger lines (REQ-017 AC5–AC7). Pure.</summary>
public static class TaskLoopRules
{
  /// <summary>A review that is not spec compliant or has a critical or important finding starts a fix round.</summary>
  public static bool NeedsFix(TaskReview review) => !review.SpecCompliant || Blocking(review).Count > 0;

  /// <summary>The findings that start a fix round; minor findings never do.</summary>
  public static IReadOnlyList<TaskFinding> Blocking(TaskReview review) =>
    review.Findings.Where(f => f.Severity >= TaskFindingSeverity.Important).ToList();

  /// <summary>The outcome of a task whose review is final: clean, or the cap is reached.</summary>
  public static TaskOutcome Outcome(TaskReview review) =>
    !review.SpecCompliant || review.Findings.Any(f => f.Severity == TaskFindingSeverity.Critical) ? TaskOutcome.Failed
    : NeedsFix(review) ? TaskOutcome.Parked
    : TaskOutcome.Clean;

  public static string PlanLine(TaskPlan plan) => $"Plan: {plan.Tasks.Count} task{(plan.Tasks.Count == 1 ? "" : "s")}";

  public static string ImplementedLine(int task, int round) => $"Task {task}: implemented (round {round})";

  /// <summary>E.g. <c>Task 1: review: not spec compliant, 2 important</c>.</summary>
  public static string ReviewLine(int task, TaskReview review)
  {
    var counts = Enum.GetValues<TaskFindingSeverity>().Reverse()
      .Select(s => (Severity: s, Count: review.Findings.Count(f => f.Severity == s)))
      .Where(x => x.Count > 0)
      .Select(x => $"{x.Count} {x.Severity.ToString().ToLowerInvariant()}");
    return $"Task {task}: review: {string.Join(", ", new[] { review.SpecCompliant ? "spec compliant" : "not spec compliant" }.Concat(counts))}";
  }

  /// <summary>E.g. <c>Task 1: fix round 1/2 (2 addressed, 0 open)</c>, after the round's re-review.</summary>
  public static string FixRoundLine(int task, int round, int maxRounds, IReadOnlyList<TaskFinding> previous, TaskReview review)
  {
    // A "not compliant" verdict without a finding still counts as one open point.
    var open = Blocking(review).Count;
    if (!review.SpecCompliant && open == 0)
    {
      open = 1;
    }

    var addressed = Math.Max(0, previous.Count - open);
    return $"Task {task}: fix round {round}/{maxRounds} ({addressed} addressed, {open} open)";
  }

  public static string CompleteLine(int task, int parked) =>
    parked == 0 ? $"Task {task}: complete (review clean)" : $"Task {task}: complete ({parked} parked)";

  public static string DeferredLine(int task, TaskFinding finding) => $"Task {task}: minor (deferred): {finding}";

  public static string ParkedQuestion(int task, TaskFinding finding) =>
    $"Task {task}: review finding parked after the last fix round, please decide: {finding}";

  public static string FailedQuestion(int task, int rounds, TaskReview review)
  {
    var open = review.Findings.Where(f => f.Severity >= TaskFindingSeverity.Important).Select(f => f.ToString()).ToList();
    if (!review.SpecCompliant && open.Count == 0)
    {
      open.Add("the reviewer found the task not spec compliant");
    }

    return $"Task {task} did not pass its review after {rounds} fix round{(rounds == 1 ? "" : "s")}: {string.Join("; ", open)}";
  }
}
