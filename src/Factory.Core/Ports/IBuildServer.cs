namespace Factory.Core.Ports;

/// <summary>
/// Extension point: TeamCity as the factory needs it (for the
/// TeamCityExecutor, milestone 8). Ported from agent-pipeline's
/// <c>BuildServer</c> port. Implementations: <c>InMemoryTeamCity</c> (demo,
/// tests); the REST client arrives in milestone 2.
/// </summary>
public interface IBuildServer
{
  /// <summary>Outbound write: queues a build. <paramref name="parameters"/> never carry Jira or Bitbucket tokens.</summary>
  Task<Build> TriggerBuildAsync(string buildTypeId, string branch, IReadOnlyDictionary<string, string> parameters, CancellationToken ct = default);

  Task<Build?> GetBuildAsync(long id, CancellationToken ct = default);

  Task<IReadOnlyList<BuildArtifact>> ListArtifactsAsync(long buildId, CancellationToken ct = default);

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

public sealed record BuildArtifact(string Path, long Size);
