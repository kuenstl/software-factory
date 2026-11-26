using Factory.Core.Ports;

namespace Factory.Connectors.Fakes;

/// <summary>
/// What a simulated build agent returns for a build: whether it succeeded and its artifacts.
/// </summary>
public sealed record SimulatedBuildResult(bool Succeeded, IReadOnlyDictionary<string, byte[]> Artifacts);

/// <summary>
/// In-memory TeamCity for demo mode and tests. Builds stay queued until a
/// test or the demo moves them on with <see cref="Start"/> and <see cref="Finish"/>,
/// or, when an <see cref="Agent"/> is set, until the build is first read: the agent
/// then runs it to the end. Nothing advances by time (deterministic). Thread-safe.
/// </summary>
public sealed class InMemoryTeamCity : IBuildServer
{
  private readonly HashSet<long> _cancelled = [];
  private readonly object _gate = new();
  private readonly HashSet<string> _buildTypes;
  private readonly List<Build> _builds = [];
  private readonly Dictionary<long, IReadOnlyDictionary<string, string>> _parameters = [];
  private readonly Dictionary<long, IReadOnlyDictionary<string, string>> _passwords = [];
  private readonly Dictionary<long, Dictionary<string, byte[]>> _artifacts = [];
  private long _nextId = 1_001;

  public InMemoryTeamCity(IEnumerable<string> buildTypes)
  {
    _buildTypes = buildTypes.ToHashSet(StringComparer.Ordinal);
  }

  /// <summary>
  /// The simulated build agent of demo mode: gets the build, its parameters and its password
  /// parameters, and returns the result. <c>null</c>: builds wait for <see cref="Finish"/>.
  /// </summary>
  public Func<Build, IReadOnlyDictionary<string, string>, IReadOnlyDictionary<string, string>, CancellationToken, Task<SimulatedBuildResult>>? Agent { get; set; }

  public Task<Build> TriggerBuildAsync(string buildTypeId, string branch, IReadOnlyDictionary<string, string> parameters, IReadOnlyDictionary<string, string>? passwords = null, CancellationToken ct = default)
  {
    lock (_gate)
    {
      if (!_buildTypes.Contains(buildTypeId))
      {
        throw new KeyNotFoundException($"Build configuration {buildTypeId} does not exist");
      }

      var build = new Build(_nextId++, buildTypeId, branch, BuildState.Queued, false, "Queued");
      _builds.Add(build);
      _parameters[build.Id] = new Dictionary<string, string>(parameters);
      _passwords[build.Id] = new Dictionary<string, string>(passwords ?? new Dictionary<string, string>());
      _artifacts[build.Id] = [];
      return Task.FromResult(build);
    }
  }

  public Task CancelBuildAsync(long id, string comment, CancellationToken ct = default)
  {
    lock (_gate)
    {
      var build = Require(id);
      if (build.State != BuildState.Finished)
      {
        Replace(build, build with { State = BuildState.Finished, Succeeded = false, StatusText = "Canceled: " + comment });
        _cancelled.Add(id);
      }

      return Task.CompletedTask;
    }
  }

  /// <summary>Test helper: whether the build was cancelled.</summary>
  public bool WasCancelled(long id)
  {
    lock (_gate)
    {
      return _cancelled.Contains(id);
    }
  }

  public async Task<Build?> GetBuildAsync(long id, CancellationToken ct = default)
  {
    Build? queued;
    IReadOnlyDictionary<string, string> parameters, passwords;
    lock (_gate)
    {
      queued = _builds.FirstOrDefault(b => b.Id == id);
      if (Agent is null || queued is not { State: BuildState.Queued })
      {
        return queued;
      }

      parameters = _parameters[id];
      passwords = _passwords[id];
      Replace(queued, queued with { State = BuildState.Running, StatusText = "Running" });
    }

    // The agent runs outside the lock: it may call back into the server, as a real agent would.
    SimulatedBuildResult result;
    try
    {
      result = await Agent(queued, parameters, passwords, ct);
    }
    catch (OperationCanceledException)
    {
      // The reader gave up, not the build: back to the queue, so the next read runs it.
      lock (_gate)
      {
        var running = _builds.First(b => b.Id == id);
        Replace(running, running with { State = BuildState.Queued, StatusText = "Queued" });
      }

      throw;
    }
    catch (Exception e)
    {
      result = new SimulatedBuildResult(false, new Dictionary<string, byte[]> { ["build.log"] = System.Text.Encoding.UTF8.GetBytes(e.Message) });
    }

    Finish(id, result.Succeeded, result.Artifacts);
    lock (_gate)
    {
      return _builds.First(b => b.Id == id);
    }
  }

  public Task<IReadOnlyList<BuildArtifact>> ListArtifactsAsync(long buildId, CancellationToken ct = default)
  {
    lock (_gate)
    {
      Require(buildId);
      IReadOnlyList<BuildArtifact> artifacts = _artifacts[buildId]
        .OrderBy(a => a.Key, StringComparer.Ordinal)
        .Select(a => new BuildArtifact(a.Key, a.Value.LongLength))
        .ToList();
      return Task.FromResult(artifacts);
    }
  }

  public Task<byte[]> DownloadArtifactAsync(long buildId, string path, CancellationToken ct = default)
  {
    lock (_gate)
    {
      Require(buildId);
      return _artifacts[buildId].TryGetValue(path, out var content)
        ? Task.FromResult(content)
        : throw new KeyNotFoundException($"Build {buildId} has no artifact {path}");
    }
  }

  /// <summary>Test and demo helper: the parameters a build was triggered with.</summary>
  public IReadOnlyDictionary<string, string> ParametersOf(long buildId)
  {
    lock (_gate)
    {
      Require(buildId);
      return _parameters[buildId];
    }
  }

  /// <summary>Test helper: the names (never the values) of a build's password parameters.</summary>
  public IReadOnlyCollection<string> PasswordNamesOf(long buildId)
  {
    lock (_gate)
    {
      Require(buildId);
      return _passwords[buildId].Keys.ToList();
    }
  }

  /// <summary>Test and demo helper: an agent picked the build up.</summary>
  public void Start(long buildId)
  {
    lock (_gate)
    {
      var build = Require(buildId);
      if (build.State != BuildState.Queued)
      {
        throw new InvalidOperationException($"Build {buildId} is {build.State}");
      }

      Replace(build, build with { State = BuildState.Running, StatusText = "Running" });
    }
  }

  /// <summary>Test and demo helper: the build finished and published <paramref name="artifacts"/>.</summary>
  public void Finish(long buildId, bool succeeded, IReadOnlyDictionary<string, byte[]> artifacts)
  {
    lock (_gate)
    {
      var build = Require(buildId);
      if (build.State == BuildState.Finished)
      {
        throw new InvalidOperationException($"Build {buildId} is already finished");
      }

      foreach (var (path, content) in artifacts)
      {
        _artifacts[buildId][path] = content;
      }

      Replace(build, build with { State = BuildState.Finished, Succeeded = succeeded, StatusText = succeeded ? "Success" : "Failure" });
    }
  }

  private Build Require(long id) =>
    _builds.FirstOrDefault(b => b.Id == id) ?? throw new KeyNotFoundException($"Build {id} does not exist");

  private void Replace(Build old, Build updated) => _builds[_builds.IndexOf(old)] = updated;
}
