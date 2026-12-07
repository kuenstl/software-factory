namespace Factory.Core.Execution;

public enum ExecutionStatus
{
  Succeeded,
  Failed,
  TimedOut,
  BudgetExceeded,

  /// <summary>The agent stopped and wrote open questions instead of guessing.</summary>
  Blocked,
}

/// <summary>What an executor returns for one bundle.</summary>
/// <param name="Patch">Unified diff against <see cref="WorkspaceInfo.BaseCommit"/>; empty when nothing changed.</param>
/// <param name="Trajectory">The agent's steps as JSON lines.</param>
/// <param name="PremiumRequests">Premium requests the session used, when the executor knows; the task loop adds them up (REQ-026 AC9).</param>
public sealed record ExecutionResult(
  ExecutionStatus Status,
  string Patch,
  TestResults Tests,
  RunReport Report,
  IReadOnlyList<TokenUsage> TokenUsage,
  IReadOnlyList<string> Trajectory,
  TimeSpan Duration,
  double PremiumRequests = 0);

/// <summary>Result of the run type's test command.</summary>
public sealed record TestResults(string Command, int Passed, int Failed, int Skipped, string Output);

/// <summary>The run report the agent writes.</summary>
public sealed record RunReport(string Summary, IReadOnlyList<string> OpenQuestions, IReadOnlyList<string> StepsTaken);

/// <summary>Tokens spent on one context source, e.g. <c>spec</c>, <c>repository</c>, <c>prompt</c>.</summary>
public class TokenUsage
{
  public string Source { get; set; } = "";

  public long Tokens { get; set; }
}
