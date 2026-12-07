namespace Factory.Core.Ports;

/// <summary>When no TeamCity is configured (REQ-018): every call says so.</summary>
public sealed class NoBuildServer : IBuildServer
{
  private static InvalidOperationException Off() => new("No TeamCity is configured (Factory:TeamCity:BaseUrl)");

  public Task<Build> TriggerBuildAsync(string buildTypeId, string branch, IReadOnlyDictionary<string, string> parameters, IReadOnlyDictionary<string, string>? passwords = null, CancellationToken ct = default) => throw Off();

  public Task<Build?> GetBuildAsync(long id, CancellationToken ct = default) => throw Off();

  public Task<IReadOnlyList<BuildArtifact>> ListArtifactsAsync(long buildId, CancellationToken ct = default) => throw Off();

  public Task<byte[]> DownloadArtifactAsync(long buildId, string path, CancellationToken ct = default) => throw Off();
}
