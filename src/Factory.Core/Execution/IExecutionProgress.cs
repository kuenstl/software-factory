using Factory.Core.Bundles;

namespace Factory.Core.Execution;

/// <summary>
/// Extension point: what a run is doing while it runs, for its page (REQ-006 AC11, ADR-0080).
/// </summary>
/// <remarks>
/// Display only. The <see cref="ExecutionResult"/> stays the source of truth: what an executor reports
/// here is kept in memory and forgotten when the run ends. Calls may come from several threads.
/// </remarks>
public interface IExecutionProgress
{
  /// <summary>The step the run is in now, in words, e.g. "agent working".</summary>
  void Phase(string phase);

  /// <summary>One more line of the agent's trajectory (JSON), as it will stand in the result.</summary>
  void Line(string trajectoryLine);

  /// <summary>The tokens the agent used so far.</summary>
  void Tokens(long total);
}

/// <summary>Progress that goes nowhere, for callers that do not show it.</summary>
public sealed class NoExecutionProgress : IExecutionProgress
{
  public static readonly NoExecutionProgress Instance = new();

  private NoExecutionProgress()
  {
  }

  public void Phase(string phase)
  {
  }

  public void Line(string trajectoryLine)
  {
  }

  public void Tokens(long total)
  {
  }
}

/// <summary>Runs an executor without showing its progress.</summary>
public static class ExecutorExtensions
{
  public static Task<ExecutionResult> ExecuteAsync(this IExecutor executor, ContextBundle bundle, WorkspaceInfo workspace, CancellationToken ct) =>
    executor.ExecuteAsync(bundle, workspace, NoExecutionProgress.Instance, ct);
}
