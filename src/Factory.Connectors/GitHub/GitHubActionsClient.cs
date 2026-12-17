using System.IO.Compression;
using System.Net;
using Factory.Connectors.Http;
using Factory.Core.Ports;

namespace Factory.Connectors.GitHub;

/// <summary>
/// GitHub Actions as the build server of the build-agent executor (REQ-033), over the REST API.
/// Every endpoint is listed in docs/api-notes/github-actions.md. A build is a workflow run of <paramref name="repo"/>;
/// the build type is the workflow file name (e.g. <c>factory-ai-run.yml</c>, from
/// github-actions/factory-ai-run.yml). Parameters become <c>workflow_dispatch</c> inputs with
/// <c>.</c> replaced by <c>_</c>. Each artifact is a zip; its files are listed as
/// <c>&lt;artifact name&gt;/&lt;path in the zip&gt;</c>, so the artifact <c>factory-out</c> holds
/// <c>factory-out/patch.diff</c>. The token is the bearer token added by <see cref="BearerTokenHandler"/>.
/// </summary>
public sealed class GitHubActionsClient(HttpClient http, GitHubOptions options, RepositoryRef repo) : IBuildServer
{
  public const string SystemName = "GitHub Actions";

  // The files of the last build whose artifacts were read: the executor lists them, then downloads each.
  private (long BuildId, Dictionary<string, byte[]> Files)? _artifacts;

  /// <exception cref="InvalidOperationException">
  /// <paramref name="passwords"/> is not empty: dispatch inputs are not secret, so a token must be a repository secret.
  /// </exception>
  public async Task<Build> TriggerBuildAsync(string buildTypeId, string branch, IReadOnlyDictionary<string, string> parameters, IReadOnlyDictionary<string, string>? passwords = null, CancellationToken ct = default)
  {
    if (passwords is { Count: > 0 })
    {
      throw new InvalidOperationException("GitHub Actions has no password inputs; store the Copilot token as the repository secret COPILOT_GITHUB_TOKEN instead");
    }

    var inputs = parameters.ToDictionary(p => p.Key.Replace('.', '_'), p => p.Value, StringComparer.Ordinal);
    var path = $"{RepoPath}/actions/workflows/{RestCalls.Segment(buildTypeId)}/dispatches";
    var response = await RestCalls.SendAsync(http, Request(HttpMethod.Post, path, new GitHubDispatch(branch, inputs)), SystemName, $"Workflow {buildTypeId}", ct);
    // UNVERIFIED: the docs of the current API version document 200 with the run id; older versions may answer 204.
    if (response.StatusCode == HttpStatusCode.NoContent || response.Content.Headers.ContentLength == 0)
    {
      response.Dispose();
      throw new ConnectorException(SystemName, response.StatusCode, $"the dispatch of {buildTypeId} returned no run id; Factory:GitHub:ApiVersion ({options.ApiVersion}) may be too old");
    }

    var dispatched = await RestCalls.ReadAsync<GitHubDispatchResult>(response, SystemName, ct);
    return new Build(dispatched.WorkflowRunId, buildTypeId, branch, BuildState.Queued, false, "queued");
  }

  public async Task CancelBuildAsync(long id, string comment, CancellationToken ct = default)
  {
    // A workflow run takes no cancel comment; the audit log keeps the reason.
    var build = await GetBuildAsync(id, ct) ?? throw new KeyNotFoundException($"Build {id} does not exist");
    if (build.State == BuildState.Finished)
    {
      return;
    }

    using var response = await RestCalls.SendAsync(http, Request(HttpMethod.Post, $"{RepoPath}/actions/runs/{id}/cancel"), SystemName, $"Build {id}", ct);
  }

  public async Task<Build?> GetBuildAsync(long id, CancellationToken ct = default)
  {
    var response = await RestCalls.SendOrNullAsync(http, Request(HttpMethod.Get, $"{RepoPath}/actions/runs/{id}"), SystemName, ct);
    return response is null ? null : ToBuild(await RestCalls.ReadAsync<GitHubWorkflowRun>(response, SystemName, ct));
  }

  public async Task<IReadOnlyList<BuildArtifact>> ListArtifactsAsync(long buildId, CancellationToken ct = default)
  {
    var files = await FilesAsync(buildId, ct);
    return files.Select(f => new BuildArtifact(f.Key, f.Value.LongLength)).OrderBy(a => a.Path, StringComparer.Ordinal).ToList();
  }

  public async Task<byte[]> DownloadArtifactAsync(long buildId, string path, CancellationToken ct = default) =>
    (await FilesAsync(buildId, ct)).TryGetValue(path, out var content)
      ? content
      : throw new KeyNotFoundException($"Artifact {path} of build {buildId} does not exist");

  private string RepoPath => GitHubRest.RepoPath(repo);

  private HttpRequestMessage Request(HttpMethod method, string path, object? body = null, string accept = GitHubRest.Json) =>
    GitHubRest.Request(options, method, path, body, accept);

  private async Task<Dictionary<string, byte[]>> FilesAsync(long buildId, CancellationToken ct)
  {
    if (_artifacts is { } cached && cached.BuildId == buildId)
    {
      return cached.Files;
    }

    var files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
    long kept = 0;
    for (var page = 1; ; page++)
    {
      var response = await RestCalls.SendAsync(http, Request(HttpMethod.Get, $"{RepoPath}/actions/runs/{buildId}/artifacts?per_page={options.PageSize}&page={page}"), SystemName, $"Build {buildId}", ct);
      var listed = await RestCalls.ReadAsync<GitHubArtifacts>(response, SystemName, ct);
      foreach (var artifact in listed.Artifacts.Where(a => !a.Expired))
      {
        kept = await ReadZipAsync(artifact, files, kept, ct);
      }

      if (listed.Artifacts.Count < options.PageSize)
      {
        break;
      }
    }

    _artifacts = (buildId, files);
    return files;
  }

  // The download answers with a redirect to a short-lived URL; HttpClient follows it and drops the
  // Authorization header on the way (docs/api-notes/github-actions.md), so the token never reaches the storage host.
  /// <param name="kept">The bytes of the build's files read so far.</param>
  /// <returns><paramref name="kept"/> plus the bytes of this artifact's files.</returns>
  private async Task<long> ReadZipAsync(GitHubArtifact artifact, Dictionary<string, byte[]> files, long kept, CancellationToken ct)
  {
    var request = Request(HttpMethod.Get, $"{RepoPath}/actions/artifacts/{artifact.Id}/zip", accept: "*/*");
    var what = $"Artifact {artifact.Name}";
    // The build ran an agent and its code: the zip's size and what it unpacks to are its choice.
    using var response = await RestCalls.SendAsync(http, request, SystemName, what, ct, HttpCompletionOption.ResponseHeadersRead);
    using var zip = new ZipArchive(new MemoryStream(await RestCalls.ReadBytesAsync(response, BuildArtifact.MaxSize, http.Timeout, SystemName, what, ct)), ZipArchiveMode.Read);
    // UNVERIFIED: upload-artifact puts the files of a single uploaded folder at the zip's root.
    foreach (var entry in zip.Entries.Where(e => !e.FullName.EndsWith('/')))
    {
      var path = $"{artifact.Name}/{entry.FullName.Replace('\\', '/')}";
      using var content = entry.Open();
      var bytes = await RestCalls.ReadBytesAsync(content, BuildArtifact.MaxSize, ct)
        ?? throw new ConnectorException(SystemName, response.StatusCode, $"Artifact {path} is larger than the {BuildArtifact.MaxSize / (1024 * 1024)} MiB the factory reads");
      // All of a build's files are kept in memory: many small zips, or one that unpacks to many large files, add up.
      kept += bytes.LongLength;
      if (kept > BuildArtifact.MaxTotalSize)
      {
        throw new ConnectorException(SystemName, response.StatusCode, $"The artifacts of the build are larger than the {BuildArtifact.MaxTotalSize / (1024 * 1024)} MiB the factory reads");
      }

      files[path] = bytes;
    }

    return kept;
  }

  private static Build ToBuild(GitHubWorkflowRun run)
  {
    // status: queued, requested, waiting, pending, in_progress, completed (docs/api-notes/github-actions.md).
    var state = run.Status switch
    {
      "completed" => BuildState.Finished,
      "in_progress" => BuildState.Running,
      _ => BuildState.Queued,
    };
    var workflow = Path.GetFileName(run.Path ?? "");
    return new Build(run.Id, workflow, run.HeadBranch ?? "", state, run.Conclusion == "success", run.Conclusion ?? run.Status ?? "");
  }
}
