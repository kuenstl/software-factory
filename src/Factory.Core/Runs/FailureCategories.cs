using Factory.Core.Domain;
using Factory.Core.Execution;

namespace Factory.Core.Runs;

/// <summary>Why a run went wrong, as the morning report groups it (REQ-006 business rules). Pure.</summary>
public static class FailureCategories
{
  /// <returns><c>null</c> when nothing went wrong.</returns>
  public static FailureCategory? Of(RunStatus status, RunResult result) => (status, result.Status) switch
  {
    (RunStatus.Rejected, _) => null, // the guard's reason says it all
    (_, ExecutionStatus.Blocked) => FailureCategory.Spec,
    (_, ExecutionStatus.TimedOut or ExecutionStatus.BudgetExceeded) => FailureCategory.Context,
    (RunStatus.Failed, _) when result.TestsFailed > 0 => FailureCategory.Prompt,
    (RunStatus.Failed, _) when result.OpenQuestions.Any(TaskLoop.TaskLoopRules.IsReviewFailure) => FailureCategory.Prompt,
    (RunStatus.Failed, _) => FailureCategory.Infrastructure,
    (RunStatus.Succeeded, _) when result.ScenariosTotal is > 0 && result.ScenariosPassed < result.ScenariosTotal => FailureCategory.MissingTests,
    _ => null,
  };

  public static string Name(FailureCategory category) => category switch
  {
    FailureCategory.MissingTests => "missing tests",
    _ => category.ToString().ToLowerInvariant(),
  };
}
