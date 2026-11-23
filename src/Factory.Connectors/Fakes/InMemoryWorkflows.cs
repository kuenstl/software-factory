using Factory.Core.Ports;

namespace Factory.Connectors.Fakes;

/// <summary>
/// In-memory GitHub Actions for demo mode and tests. A dispatched run stays queued until it is
/// first read; then the <see cref="Runner"/> (the simulated runner of demo mode) runs it to the end
/// with the bundle it finds on the bundle branch. Without a runner, runs stay queued. Thread-safe.
/// </summary>
public sealed class InMemoryWorkflows(IEnumerable<string> workflows) : IWorkflowService
{
  private readonly object _gate = new();
  private readonly HashSet<string> _workflows = workflows.ToHashSet(StringComparer.Ordinal);
  private readonly Dictionary<string, byte[]> _branches = new(StringComparer.Ordinal);
  private readonly Dictionary<long, (WorkflowRun Run, IReadOnlyDictionary<string, string> Inputs)> _runs = [];
  private readonly Dictionary<long, Dictionary<string, IReadOnlyDictionary<string, byte[]>>> _artifacts = [];
  private long _nextId = 5_001;

  /// <summary>The simulated runner: gets the inputs and the bundle zip, returns success and the artifacts by name.</summary>
  public Func<IReadOnlyDictionary<string, string>, byte[]?, CancellationToken, Task<(bool Succeeded, IReadOnlyDictionary<string, IReadOnlyDictionary<string, byte[]>> Artifacts)>>? Runner { get; set; }

  public Task PublishBundleAsync(string branch, byte[] zip, CancellationToken ct = default)
  {
    lock (_gate)
    {
      if (_branches.ContainsKey(branch))
      {
        throw new InvalidOperationException($"Branch {branch} already exists");
      }

      _branches[branch] = zip;
    }

    return Task.CompletedTask;
  }

  public Task DeleteBranchAsync(string branch, CancellationToken ct = default)
  {
    lock (_gate)
    {
      _branches.Remove(branch);
    }

    return Task.CompletedTask;
  }

  public Task<WorkflowRun> DispatchAsync(string workflow, string reference, IReadOnlyDictionary<string, string> inputs, CancellationToken ct = default)
  {
    lock (_gate)
    {
      if (!_workflows.Contains(workflow))
      {
        throw new KeyNotFoundException($"Workflow {workflow} does not exist");
      }

      var id = _nextId++;
      var run = new WorkflowRun(id, "queued", null, $"https://github.example.test/actions/runs/{id}");
      _runs[id] = (run, new Dictionary<string, string>(inputs));
      _artifacts[id] = [];
      return Task.FromResult(run);
    }
  }

  public async Task<WorkflowRun?> GetRunAsync(long id, CancellationToken ct = default)
  {
    WorkflowRun run;
    IReadOnlyDictionary<string, string> inputs;
    byte[]? bundle;
    lock (_gate)
    {
      if (!_runs.TryGetValue(id, out var entry))
      {
        return null;
      }

      (run, inputs) = entry;
      if (Runner is null || run.Status != "queued")
      {
        return run;
      }

      bundle = _branches.GetValueOrDefault(inputs.GetValueOrDefault("bundle_branch") ?? "");
      _runs[id] = (run with { Status = "in_progress" }, inputs);
    }

    try
    {
      var (succeeded, artifacts) = await Runner(inputs, bundle, ct);
      lock (_gate)
      {
        foreach (var (name, files) in artifacts)
        {
          _artifacts[id][name] = files;
        }

        _runs[id] = (run with { Status = "completed", Conclusion = succeeded ? "success" : "failure" }, inputs);
      }
    }
    catch (OperationCanceledException)
    {
      lock (_gate)
      {
        _runs[id] = (run, inputs); // back to queued: the reader gave up, not the run
      }

      throw;
    }

    lock (_gate)
    {
      return _runs[id].Run;
    }
  }

  public Task<IReadOnlyDictionary<string, byte[]>> DownloadArtifactAsync(long runId, string name, CancellationToken ct = default)
  {
    lock (_gate)
    {
      return _artifacts.TryGetValue(runId, out var artifacts) && artifacts.TryGetValue(name, out var files)
        ? Task.FromResult(files)
        : throw new KeyNotFoundException($"Run {runId} has no artifact {name}");
    }
  }

  /// <summary>Test helper: the branches that still exist.</summary>
  public IReadOnlyCollection<string> Branches
  {
    get
    {
      lock (_gate)
      {
        return _branches.Keys.ToList();
      }
    }
  }

  /// <summary>Test helper: a run's inputs.</summary>
  public IReadOnlyDictionary<string, string> InputsOf(long runId)
  {
    lock (_gate)
    {
      return _runs[runId].Inputs;
    }
  }
}
