using System.IO.Compression;
using System.Net;
using Factory.Connectors.Bitbucket;
using Factory.Connectors.Http;
using Factory.Core.Ports;
using Factory.Core.Secrets;

namespace Factory.Connectors.GitHub;

/// <summary>
/// GitHub Actions for the GitHub Actions executor (REQ-017 AC5): the bundle on a branch of its
/// own, <c>workflow_dispatch</c> with <c>return_run_details</c> (so the run id comes back), the run's
/// status, and its artifact. The artifact download answers with a redirect to storage, which is
/// followed without the token.
/// </summary>
/// <param name="storage">Follows the artifact redirect; has no token.</param>
public sealed class GitHubActionsClient(HttpClient http, HttpClient storage, GitHubOptions options, ISecretProvider secrets) : IWorkflowService
{
  private RepositoryRef Repo => new(options.Owner, options.Repository);

  private string Path => GitHubApi.RepoPath(Repo);

  public async Task PublishBundleAsync(string branch, byte[] zip, CancellationToken ct = default)
  {
    var token = await secrets.GetSecretAsync(options.TokenSecret, ct);
    await new GitCliPusher(options.CommitterName, options.CommitterEmail, new GitAuth(options.GitUser))
      .PushFilesAsync(GitHubSourceControl.CloneUrlOf(options, Repo), token, branch, new Dictionary<string, byte[]> { ["bundle.zip"] = zip }, $"Software Factory bundle {branch}", ct);
  }

  /// <summary><c>DELETE /repos/{owner}/{repo}/git/refs/heads/{branch}</c>; a branch that is gone already (404, 422) is fine.</summary>
  public async Task DeleteBranchAsync(string branch, CancellationToken ct = default)
  {
    var path = $"{Path}/git/refs/heads/{string.Join('/', branch.Split('/').Select(RestCalls.Segment))}";
    using var response = await http.SendAsync(GitHubApi.Request(HttpMethod.Delete, path), ct);
    if (!response.IsSuccessStatusCode && response.StatusCode is not (HttpStatusCode.NotFound or HttpStatusCode.UnprocessableEntity))
    {
      throw new ConnectorException(GitHubApi.SystemName, response.StatusCode, $"DELETE {path} failed with {(int)response.StatusCode}");
    }
  }

  public async Task<WorkflowRun> DispatchAsync(string workflow, string reference, IReadOnlyDictionary<string, string> inputs, CancellationToken ct = default)
  {
    var dispatched = await GitHubApi.SendAsync<GhDispatched>(http,
      GitHubApi.Request(HttpMethod.Post, $"{Path}/actions/workflows/{RestCalls.Segment(workflow)}/dispatches", new { @ref = reference, inputs, return_run_details = true }),
      $"Workflow {workflow}", ct);
    return new WorkflowRun(dispatched.WorkflowRunId, "queued", null, dispatched.HtmlUrl ?? "");
  }

  public async Task<WorkflowRun?> GetRunAsync(long id, CancellationToken ct = default) =>
    await GitHubApi.SendOrNullAsync<GhRun>(http, GitHubApi.Request(HttpMethod.Get, $"{Path}/actions/runs/{id}"), ct) is { } run
      ? new WorkflowRun(run.Id, run.Status ?? "", run.Conclusion, run.HtmlUrl ?? "")
      : null;

  public async Task<IReadOnlyDictionary<string, byte[]>> DownloadArtifactAsync(long runId, string name, CancellationToken ct = default)
  {
    var list = await GitHubApi.SendAsync<GhArtifacts>(http, GitHubApi.Request(HttpMethod.Get, $"{Path}/actions/runs/{runId}/artifacts?name={RestCalls.Segment(name)}"), $"Run {runId}", ct);
    var artifact = list.Artifacts.FirstOrDefault(a => a.Name == name && !a.Expired) ?? throw new KeyNotFoundException($"Run {runId} has no artifact {name}");

    using var redirect = await http.SendAsync(GitHubApi.Request(HttpMethod.Get, $"{Path}/actions/artifacts/{artifact.Id}/zip"), HttpCompletionOption.ResponseHeadersRead, ct);
    byte[] zip;
    if (redirect.StatusCode is HttpStatusCode.Found or HttpStatusCode.Redirect or HttpStatusCode.TemporaryRedirect && redirect.Headers.Location is { } location)
    {
      zip = await storage.GetByteArrayAsync(location, ct); // a signed storage URL: no token goes there
    }
    else if (redirect.IsSuccessStatusCode)
    {
      zip = await redirect.Content.ReadAsByteArrayAsync(ct);
    }
    else
    {
      throw new ConnectorException(GitHubApi.SystemName, redirect.StatusCode, $"The artifact {name} of run {runId} cannot be downloaded ({(int)redirect.StatusCode})");
    }

    var files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
    using var archive = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read);
    foreach (var entry in archive.Entries.Where(e => !e.FullName.EndsWith('/')))
    {
      using var content = entry.Open();
      using var copy = new MemoryStream();
      await content.CopyToAsync(copy, ct);
      files[entry.FullName] = copy.ToArray();
    }

    return files;
  }
}
