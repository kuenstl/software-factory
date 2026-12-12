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
/// <param name="Model">The model id the executor asked for; <c>null</c> when it left the choice to the agent's runtime (REQ-005 AC10).</param>
public sealed record ExecutionResult(
  ExecutionStatus Status,
  string Patch,
  TestResults Tests,
  RunReport Report,
  IReadOnlyList<TokenUsage> TokenUsage,
  IReadOnlyList<string> Trajectory,
  TimeSpan Duration,
  string? Model = null);

/// <summary>Result of the run type's test command.</summary>
public sealed record TestResults(string Command, int Passed, int Failed, int Skipped, string Output);

/// <summary>The run report the agent writes.</summary>
/// <param name="Changes">The agent's reason for each file it changed (REQ-4gb8), as it wrote them; the factory filters them.</param>
public sealed record RunReport(string Summary, IReadOnlyList<string> OpenQuestions, IReadOnlyList<string> StepsTaken, IReadOnlyList<ChangeNote>? Changes = null)
{
  /// <summary><see cref="Changes"/>, never <c>null</c>.</summary>
  public IReadOnlyList<ChangeNote> ChangeNotes => Changes ?? [];
}

/// <summary>Why the agent changed one file (REQ-4gb8): its own account, untrusted text.</summary>
public class ChangeNote
{
  public ChangeNote()
  {
  }

  public ChangeNote(string path, string why)
  {
    Path = path;
    Why = why;
  }

  public string Path { get; set; } = "";

  public string Why { get; set; } = "";
}

/// <summary>Tokens spent on one context source, e.g. <c>spec</c>, <c>repository</c>, <c>prompt</c>.</summary>
public class TokenUsage
{
  public string Source { get; set; } = "";

  public long Tokens { get; set; }
}
