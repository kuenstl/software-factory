namespace Factory.Core.Ports;

/// <summary>
/// Extension point: TeamCity as the factory needs it (for the
/// BuildAgentExecutor, milestone 8). Ported from agent-pipeline's
/// <c>BuildServer</c> port. Implementations: <c>InMemoryTeamCity</c> (demo,
/// tests); the REST client arrives in milestone 2.
/// </summary>
public interface IBuildServer
{
  /// <summary>Outbound write: queues a build. Parameters never carry Jira, Bitbucket or TeamCity tokens.</summary>
  /// <param name="passwords">
  /// Parameters sent as TeamCity password parameters, whose values TeamCity hides from the UI, build
  /// logs and REST responses (REQ-014 AC2: only the Copilot token).
  /// </param>
  /// <exception cref="KeyNotFoundException">The build configuration does not exist.</exception>
  Task<Build> TriggerBuildAsync(string buildTypeId, string branch, IReadOnlyDictionary<string, string> parameters, IReadOnlyDictionary<string, string>? passwords = null, CancellationToken ct = default);

  /// <summary>
  /// Outbound write: cancels a queued or running build and does not queue it again (REQ-014 AC13).
  /// A finished build is left as it is.
  /// </summary>
  /// <exception cref="KeyNotFoundException">The build does not exist.</exception>
  Task CancelBuildAsync(long id, string comment, CancellationToken ct = default);

  /// <summary>A queued, running or finished build, or <c>null</c> when it does not exist.</summary>
  Task<Build?> GetBuildAsync(long id, CancellationToken ct = default);

  /// <summary>Every artifact file of the build (folders are walked), by path.</summary>
  /// <exception cref="KeyNotFoundException">The build does not exist.</exception>
  Task<IReadOnlyList<BuildArtifact>> ListArtifactsAsync(long buildId, CancellationToken ct = default);

  /// <exception cref="KeyNotFoundException">The build or the artifact does not exist.</exception>
  /// <exception cref="ConnectorException">The artifact is larger than <see cref="BuildArtifact.MaxSize"/>.</exception>
  Task<byte[]> DownloadArtifactAsync(long buildId, string path, CancellationToken ct = default);
}

/// <summary>TeamCity's build states.</summary>
public enum BuildState
{
  Queued,
  Running,
  Finished,
}

/// <summary>A build; <see cref="Succeeded"/> is meaningful once <see cref="State"/> is <see cref="BuildState.Finished"/>.</summary>
public sealed record Build(long Id, string BuildTypeId, string Branch, BuildState State, bool Succeeded, string StatusText);

public sealed record BuildArtifact(string Path, long Size)
{
  /// <summary>
  /// The largest artifact a build server hands to the factory, 32 MiB. A build runs an agent and the code it wrote,
  /// so its artifacts are untrusted (QUAL-004): one that is larger is refused instead of read into memory.
  /// </summary>
  public const long MaxSize = 32 * 1024 * 1024;

  /// <summary>The most a build server keeps of one build's artifacts when it has to read them all at once (GitHub Actions' zips), 128 MiB.</summary>
  public const long MaxTotalSize = 4 * MaxSize;
}
