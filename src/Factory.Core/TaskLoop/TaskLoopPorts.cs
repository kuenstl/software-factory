namespace Factory.Core.TaskLoop;

/// <summary>One small task of a plan (REQ-017 AC2).</summary>
/// <param name="Number">1-based, in the order the tasks run.</param>
/// <param name="Brief">What the task must deliver and which tests prove it; model output, so untrusted.</param>
/// <param name="Files">Repository paths the task is expected to touch.</param>
public sealed record PlannedTask(int Number, string Title, string Brief, IReadOnlyList<string> Files);

/// <summary>The planner's answer.</summary>
/// <param name="OpenQuestions">Questions instead of a plan; any question ends the run Blocked.</param>
public sealed record TaskPlan(IReadOnlyList<PlannedTask> Tasks, IReadOnlyList<string> OpenQuestions, long Tokens);

/// <summary>What the planner session gets. Ticket, spec and impact files are untrusted (QUAL-004).</summary>
/// <param name="Instructions"><c>factory/task-loop/planner.md</c>.</param>
/// <param name="Task">The bundle's <c>task.md</c>, already delimited.</param>
/// <param name="Spec">The approved spec as written.</param>
public sealed record TaskPlanRequest(
  string Instructions,
  string TicketKey,
  string Task,
  string Spec,
  IReadOnlyList<string> ImpactFiles,
  int MaxTasks);

/// <summary>
/// Extension point: one fresh planner session per run, with no tools (REQ-017 AC2).
/// Implementations: <c>DemoTaskPlanner</c> (demo mode, tests), <c>CopilotTaskPlanner</c>.
/// </summary>
public interface ITaskPlanner
{
  Task<TaskPlan> PlanAsync(TaskPlanRequest request, CancellationToken ct = default);
}

/// <summary>Severity of a task review finding, as Superpowers' task reviewer rates it.</summary>
public enum TaskFindingSeverity
{
  /// <summary>Never starts a fix round; listed as deferred.</summary>
  Minor,

  /// <summary>The task cannot be trusted until it is fixed; parked at the cap.</summary>
  Important,

  /// <summary>Must be fixed; open at the cap, it fails the run.</summary>
  Critical,
}

/// <summary>One finding of a task review.</summary>
/// <param name="Line">A line of the new file version, when the reviewer named one.</param>
public sealed record TaskFinding(TaskFindingSeverity Severity, string File, int? Line, string Text)
{
  public override string ToString() => $"{Severity.ToString().ToLowerInvariant()}: {File}{(Line is { } l ? ":" + l : "")}: {Text}";
}

/// <summary>A task reviewer's answer: the spec verdict and the findings still open.</summary>
public sealed record TaskReview(bool SpecCompliant, IReadOnlyList<TaskFinding> Findings, long Tokens);

/// <summary>
/// What the task reviewer session gets (REQ-017 AC4). Deliberately no implementer report or
/// trajectory: the reviewer judges the diff, not the implementer's claims.
/// </summary>
/// <param name="Instructions"><c>factory/task-loop/task-reviewer.md</c>.</param>
/// <param name="Diff">The task's whole change so far: every round of this task, nothing of earlier tasks.</param>
/// <param name="PreviousFindings">The findings the last round was asked to fix; empty on the first review.</param>
public sealed record TaskReviewRequest(
  string Instructions,
  PlannedTask Task,
  string Spec,
  IReadOnlyList<string> AcceptanceCriteria,
  string Diff,
  IReadOnlyList<TaskFinding> PreviousFindings);

/// <summary>
/// Extension point: one fresh task reviewer session per review, with no tools (REQ-017 AC4, AC5).
/// Implementations: <c>DemoTaskReviewer</c> (demo mode, tests), <c>CopilotTaskReviewer</c>.
/// </summary>
public interface ITaskReviewer
{
  Task<TaskReview> ReviewAsync(TaskReviewRequest request, CancellationToken ct = default);
}
