using Factory.Core.Ports;

namespace Factory.Connectors.Fakes;

/// <summary>
/// In-memory TeamCity for demo mode and tests. Builds stay queued until a
/// test or the demo moves them on with <see cref="Start"/> and <see cref="Finish"/>;
/// nothing advances by time (deterministic). Thread-safe.
/// </summary>
public sealed class InMemoryTeamCity : IBuildServer
{
  private readonly object _gate = new();
  private readonly HashSet<string> _buildTypes;
  private readonly List<Build> _builds = [];
  private readonly Dictionary<long, IReadOnlyDictionary<string, string>> _parameters = [];
  private readonly Dictionary<long, Dictionary<string, byte[]>> _artifacts = [];
  private long _nextId = 1_001;

  public InMemoryTeamCity(IEnumerable<string> buildTypes)
  {
    _buildTypes = buildTypes.ToHashSet(StringComparer.Ordinal);
  }

  public Task<Build> TriggerBuildAsync(string buildTypeId, string branch, IReadOnlyDictionary<string, string> parameters, CancellationToken ct = default)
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
      _artifacts[build.Id] = [];
      return Task.FromResult(build);
    }
  }

  public Task<Build?> GetBuildAsync(long id, CancellationToken ct = default)
  {
    lock (_gate)
    {
      return Task.FromResult(_builds.FirstOrDefault(b => b.Id == id));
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
