using Factory.Core.Execution;

namespace Factory.Core.Runs;

/// <summary>
/// Why an executor's run failed, in words, for the run's summary (REQ-006 AC10): no failed run stands with
/// only a category. Pure.
/// </summary>
public static class FailureReasons
{
  /// <returns><c>null</c> when the run did not fail, or when its status already says why (timed out, over budget, blocked).</returns>
  public static string? Of(ExecutionResult execution)
  {
    if (execution.Status != ExecutionStatus.Failed)
    {
      return null;
    }

    if (execution.Tests.Failed > 0)
    {
      return Tests(execution.Tests, "");
    }

    return execution.Patch.Trim().Length == 0 ? "The agent changed no file." : null;
  }

  /// <summary>A failed test command with its counts, e.g. "The test command `dotnet test` failed: 2 failed, 5 passed."</summary>
  /// <param name="where">Where it ran, e.g. " on a clean checkout with the patch"; empty for the executor's own run.</param>
  public static string Tests(TestResults tests, string where)
  {
    var command = tests.Command.Trim().Length == 0 ? "The test command" : $"The test command `{tests.Command.Trim()}`";
    return $"{command} failed{where}: {tests.Failed} failed, {tests.Passed} passed.";
  }

  /// <summary><paramref name="summary"/> followed by <paramref name="reason"/>, unless it already says it.</summary>
  public static string Append(string summary, string? reason)
  {
    if (string.IsNullOrWhiteSpace(reason) || summary.Contains(reason, StringComparison.Ordinal))
    {
      return summary;
    }

    return summary.Trim().Length == 0 ? reason : $"{summary.TrimEnd()} {reason}";
  }
}
