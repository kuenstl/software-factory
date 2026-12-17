using Factory.Connectors.Http;
using Factory.Core.Ports;

namespace Factory.Connectors.TeamCity;

/// <summary>
/// TeamCity over its REST API (<c>/app/rest</c>, JSON) for the
/// BuildAgentExecutor (REQ-015, milestone 8). Every endpoint is listed in
/// docs/api-notes/teamcity.md. Authenticates with an access token as bearer token
/// (added by <see cref="BearerTokenHandler"/>).
/// </summary>
public sealed class TeamCityClient(HttpClient http) : IBuildServer
{
  public const string SystemName = "TeamCity";

  public async Task<Build> TriggerBuildAsync(string buildTypeId, string branch, IReadOnlyDictionary<string, string> parameters, IReadOnlyDictionary<string, string>? passwords = null, CancellationToken ct = default)
  {
    var password = new TeamCityPropertyType("password");
    var body = new TeamCityQueueRequest(
      new TeamCityBuildTypeRef(buildTypeId),
      branch,
      new TeamCityProperties(parameters.Select(p => new TeamCityProperty(p.Key, p.Value))
        .Concat((passwords ?? new Dictionary<string, string>()).Select(p => new TeamCityProperty(p.Key, p.Value, password)))
        .ToList()));
    // An unknown build configuration answers 404 (TeamCity 2026.2.3, docs/api-notes/teamcity.md), mapped to KeyNotFoundException.
    var response = await RestCalls.SendAsync(http, RestCalls.Request(HttpMethod.Post, "app/rest/buildQueue", body), SystemName, $"Build configuration {buildTypeId}", ct);
    return ToBuild(await RestCalls.ReadAsync<TeamCityBuild>(response, SystemName, ct));
  }

  /// <summary>
  /// The connectivity check of the health page (REQ-008 AC1): <c>GET /app/rest/buildTypes/id:{id}</c>
  /// (<c>getBuildType</c>), so it also proves the AI build configuration exists and the token may see it.
  /// </summary>
  public async Task<string> CheckBuildTypeAsync(string buildTypeId, CancellationToken ct = default)
  {
    var path = $"app/rest/buildTypes/id:{RestCalls.Segment(buildTypeId)}?fields=id,name,paused";
    var response = await RestCalls.SendAsync(http, RestCalls.Request(HttpMethod.Get, path), SystemName, $"Build configuration {buildTypeId}", ct);
    var buildType = await RestCalls.ReadAsync<TeamCityBuildType>(response, SystemName, ct);
    return $"build configuration {buildType.Name ?? buildType.Id} ({buildType.Id})" + (buildType.Paused == true ? " is paused" : " can be read");
  }

  public async Task CancelBuildAsync(long id, string comment, CancellationToken ct = default)
  {
    // A queued build is cancelled through the build queue, a running one through builds (start-and-cancel-builds).
    var build = await GetBuildAsync(id, ct) ?? throw new KeyNotFoundException($"Build {id} does not exist");
    if (build.State == BuildState.Finished)
    {
      return;
    }

    var path = build.State == BuildState.Queued ? $"app/rest/buildQueue/id:{id}" : $"app/rest/builds/id:{id}";
    var body = new TeamCityBuildCancelRequest(comment, ReaddIntoQueue: false);
    using var response = await RestCalls.SendAsync(http, RestCalls.Request(HttpMethod.Post, path, body), SystemName, $"Build {id}", ct);
  }

  public async Task<Build?> GetBuildAsync(long id, CancellationToken ct = default)
  {
    // The builds resource returns finished and running builds; a build that is still
    // queued is also documented under the build queue, so that is asked second.
    foreach (var path in new[] { $"app/rest/builds/id:{id}", $"app/rest/buildQueue/id:{id}" })
    {
      var response = await RestCalls.SendOrNullAsync(http, RestCalls.Request(HttpMethod.Get, path), SystemName, ct);
      if (response is not null)
      {
        return ToBuild(await RestCalls.ReadAsync<TeamCityBuild>(response, SystemName, ct));
      }
    }

    return null;
  }

  public async Task<IReadOnlyList<BuildArtifact>> ListArtifactsAsync(long buildId, CancellationToken ct = default)
  {
    var artifacts = new List<BuildArtifact>();
    await WalkAsync(buildId, "", artifacts, ct);
    return artifacts.OrderBy(a => a.Path, StringComparer.Ordinal).ToList();
  }

  public async Task<byte[]> DownloadArtifactAsync(long buildId, string path, CancellationToken ct = default)
  {
    var request = RestCalls.Request(HttpMethod.Get, $"app/rest/builds/id:{buildId}/artifacts/content/{ArtifactPath(path)}", accept: "*/*");
    var what = $"Artifact {path} of build {buildId}";
    // The build ran an agent and its code: the size of what it published is its choice.
    using var response = await RestCalls.SendAsync(http, request, SystemName, what, ct, HttpCompletionOption.ResponseHeadersRead);
    return await RestCalls.ReadBytesAsync(response, BuildArtifact.MaxSize, http.Timeout, SystemName, what, ct);
  }

  // No recursive listing locator is documented, so folders (entries with "children") are walked.
  private async Task WalkAsync(long buildId, string folder, List<BuildArtifact> artifacts, CancellationToken ct)
  {
    var request = RestCalls.Request(HttpMethod.Get, $"app/rest/builds/id:{buildId}/artifacts/children/{ArtifactPath(folder)}");
    var response = await RestCalls.SendAsync(http, request, SystemName, $"Build {buildId}", ct);
    var files = await RestCalls.ReadAsync<TeamCityFiles>(response, SystemName, ct);
    foreach (var file in files.File ?? [])
    {
      var fullName = file.FullName ?? (folder.Length == 0 ? file.Name : $"{folder}/{file.Name}");
      if (file.Children is not null)
      {
        await WalkAsync(buildId, fullName, artifacts, ct);
      }
      else
      {
        artifacts.Add(new BuildArtifact(fullName, file.Size ?? 0));
      }
    }
  }

  private static string ArtifactPath(string path) => string.Join('/', path.Split('/', StringSplitOptions.RemoveEmptyEntries).Select(RestCalls.Segment));

  private static Build ToBuild(TeamCityBuild build)
  {
    var state = build.State switch
    {
      "running" => BuildState.Running,
      "finished" => BuildState.Finished,
      _ => BuildState.Queued,
    };
    return new Build(build.Id, build.BuildTypeId ?? "", build.BranchName ?? "", state, build.Status == "SUCCESS", build.StatusText ?? build.State ?? "");
  }
}
