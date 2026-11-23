namespace Factory.Core.Ports;

/// <summary>A workflow run (GitHub Actions); <see cref="Status"/> is e.g. <c>queued</c>, <c>in_progress</c>, <c>completed</c>.</summary>
/// <param name="Conclusion">Once completed: <c>success</c>, <c>failure</c>, <c>cancelled</c>, <c>timed_out</c> …</param>
public sealed record WorkflowRun(long Id, string Status, string? Conclusion, string Url)
{
  public bool Completed => Status == "completed";

  public bool Succeeded => Conclusion == "success";
}

/// <summary>
/// Extension point: runs a workflow of the code repository for the GitHub Actions executor
/// (REQ-017 AC5). The orchestrator holds the token; the workflow never gets it.
/// Implementations: <c>GitHubActionsClient</c>, <c>InMemoryWorkflows</c> (demo, tests), <see cref="NoWorkflows"/>.
/// </summary>
public interface IWorkflowService
{
  /// <summary>Outbound write: a branch holding only <c>bundle.zip</c>, for the run to check out.</summary>
  Task PublishBundleAsync(string branch, byte[] zip, CancellationToken ct = default);

  /// <summary>Outbound write: removes a bundle branch; a branch that is gone already is fine.</summary>
  Task DeleteBranchAsync(string branch, CancellationToken ct = default);

  /// <summary>Outbound write: starts <paramref name="workflow"/> (a file name) on <paramref name="reference"/>.</summary>
  /// <exception cref="KeyNotFoundException">The workflow does not exist.</exception>
  Task<WorkflowRun> DispatchAsync(string workflow, string reference, IReadOnlyDictionary<string, string> inputs, CancellationToken ct = default);

  /// <summary>The run, or <c>null</c> when it does not exist.</summary>
  Task<WorkflowRun?> GetRunAsync(long id, CancellationToken ct = default);

  /// <summary>The files inside the run's artifact <paramref name="name"/>, by path.</summary>
  /// <exception cref="KeyNotFoundException">The run has no such artifact.</exception>
  Task<IReadOnlyDictionary<string, byte[]>> DownloadArtifactAsync(long runId, string name, CancellationToken ct = default);
}

/// <summary>When no workflow provider is configured: every call says so.</summary>
public sealed class NoWorkflows : IWorkflowService
{
  private static InvalidOperationException Off() => new("No workflow provider is configured (Factory:GitHub:Actions)");

  public Task PublishBundleAsync(string branch, byte[] zip, CancellationToken ct = default) => throw Off();

  public Task DeleteBranchAsync(string branch, CancellationToken ct = default) => throw Off();

  public Task<WorkflowRun> DispatchAsync(string workflow, string reference, IReadOnlyDictionary<string, string> inputs, CancellationToken ct = default) => throw Off();

  public Task<WorkflowRun?> GetRunAsync(long id, CancellationToken ct = default) => throw Off();

  public Task<IReadOnlyDictionary<string, byte[]>> DownloadArtifactAsync(long runId, string name, CancellationToken ct = default) => throw Off();
}
