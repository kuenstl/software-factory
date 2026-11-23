using System.Text;
using System.Text.Json;
using Factory.Core.Bundles;
using Factory.Core.Execution;
using Factory.Core.Outbound;
using Factory.Core.Ports;
using Factory.Executors.TeamCity;

namespace Factory.Executors.GitHub;

/// <summary>The GitHub Actions executor (<c>Factory:GitHub:Actions</c>, REQ-017 AC5).</summary>
public sealed class GitHubActionsOptions
{
  public const string Section = "Factory:GitHub:Actions";

  public bool Enabled { get; set; }

  /// <summary>The workflow file in <c>.github/workflows/</c> (a copy of <c>github/factory-ai-run.yml</c>).</summary>
  public string Workflow { get; set; } = "factory-ai-run.yml";

  /// <summary>The branch whose workflow file runs.</summary>
  public string Ref { get; set; } = "main";

  public string Artifact { get; set; } = "factory-out";

  public TimeSpan PollInterval { get; set; } = TimeSpan.FromSeconds(15);

  /// <summary>How long a run may wait for a runner, on top of the run's timeout and the test timeout.</summary>
  public TimeSpan QueueAllowance { get; set; } = TimeSpan.FromMinutes(30);

  public TimeSpan TestTimeout { get; set; } = TimeSpan.FromMinutes(15);

  /// <summary>Model id for the CLI; <c>null</c> lets the CLI choose.</summary>
  public string? Model { get; set; }
}

/// <summary>
/// Runs the agent in a GitHub Actions workflow (REQ-017 AC5, ADR-0019). Inside the orchestrator: it
/// pushes the bundle zip (with the agent script) to <c>factory-bundles/run-&lt;id&gt;</c>, dispatches the
/// workflow with the run id and that branch, polls the run, reads <c>factory-out</c> with the same
/// rules as the TeamCity executor, and deletes the branch. The workflow gets no orchestrator token,
/// and the orchestrator needs no inbound connection. Every write goes through the
/// <see cref="OutboundWriter"/>.
/// </summary>
public sealed class GitHubActionsExecutor(
  OutboundWriter outbound,
  IWorkflowService workflows,
  GitHubActionsOptions options,
  TimeProvider time,
  Func<TimeSpan, CancellationToken, Task>? wait = null) : IExecutor
{
  public const string ExecutorName = "github-actions";

  public const string Actor = "factory";

  public const string BranchPrefix = "factory-bundles/run-";

  private readonly Func<TimeSpan, CancellationToken, Task> _wait = wait ?? ((delay, ct) => Task.Delay(delay, time, ct));

  public string Name => ExecutorName;

  public async Task<ExecutionResult> ExecuteAsync(ContextBundle bundle, WorkspaceInfo workspace, CancellationToken ct)
  {
    var manifest = bundle.Manifest;
    var started = time.GetUtcNow();
    var trajectory = new List<string>();
    void Note(string step) => trajectory.Add(JsonSerializer.Serialize(new { seq = trajectory.Count + 1, run = manifest.RunId, source = "orchestrator", step }));

    var branch = BranchPrefix + manifest.RunId.ToString(System.Globalization.CultureInfo.InvariantCulture);
    await outbound.PublishBundleBranchAsync(Actor, branch, TeamCityExecutor.Zip(bundle, workspace, options.Model, options.TestTimeout), ct);
    try
    {
      var run = await outbound.DispatchWorkflowAsync(Actor, options.Workflow, options.Ref,
        new Dictionary<string, string> { ["run_id"] = manifest.RunId.ToString(System.Globalization.CultureInfo.InvariantCulture), ["bundle_branch"] = branch }, ct);
      Note($"Dispatched {options.Workflow} on {options.Ref}: run {run.Id} {run.Url}");

      var limit = options.QueueAllowance + manifest.Budget.Timeout + options.TestTimeout;
      while (!run.Completed)
      {
        if (time.GetUtcNow() - started >= limit)
        {
          Note($"Stopped waiting for run {run.Id} ({run.Status}); the workflow's timeout ends it");
          return new ExecutionResult(ExecutionStatus.TimedOut, "", AgentArtifacts.NotRun(manifest), new RunReport($"Run {run.Id} did not finish within {limit}.", [], []), [], trajectory, time.GetUtcNow() - started);
        }

        await _wait(options.PollInterval, ct);
        run = await workflows.GetRunAsync(run.Id, ct) ?? throw new InvalidOperationException($"GitHub no longer knows run {run.Id}");
      }

      Note($"Run {run.Id} finished: {run.Conclusion}");
      var files = await ArtifactAsync(run.Id, ct);
      Task<string?> Read(string path) => Task.FromResult(files.TryGetValue(path, out var content) ? Encoding.UTF8.GetString(content) : null);
      return await AgentArtifacts.ResultAsync(Read, manifest, trajectory, $"Run {run.Id}", run.Conclusion ?? run.Status, started, time);
    }
    finally
    {
      await DeleteBranchAsync(branch);
    }
  }

  // upload-artifact stores a folder's content without the folder name; the readers expect factory-out/….
  private async Task<IReadOnlyDictionary<string, byte[]>> ArtifactAsync(long runId, CancellationToken ct)
  {
    try
    {
      var files = await workflows.DownloadArtifactAsync(runId, options.Artifact, ct);
      return files.ToDictionary(f => f.Key.StartsWith(AgentFiles.Folder, StringComparison.Ordinal) ? f.Key : AgentFiles.Folder + f.Key, f => f.Value, StringComparer.Ordinal);
    }
    catch (KeyNotFoundException)
    {
      return new Dictionary<string, byte[]>(); // the run failed before it uploaded anything
    }
  }

  // The bundle holds the spec and the prompt; it should not stay. A failed delete is audited, not fatal.
  private async Task DeleteBranchAsync(string branch)
  {
    try
    {
      await outbound.DeleteBundleBranchAsync(Actor, branch, CancellationToken.None);
    }
    catch (Exception e) when (e is not OperationCanceledException)
    {
      // recorded as code.delete-branch.failed
    }
  }
}
