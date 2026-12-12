using Factory.Connectors.Http;
using Factory.Core.Ports;

namespace Factory.Connectors.GitHub;

/// <summary>
/// The connectivity checks of the health page against GitHub (REQ-008 AC1), with the same HTTP
/// client and token as every other GitHub call. Both calls only read (docs/api-notes/github.md).
/// </summary>
public sealed class GitHubConnection(HttpClient http, GitHubOptions options)
{
  /// <summary><c>GET /repos/{owner}/{repo}</c> ("Get a repository"): the token may read the repository.</summary>
  public async Task<string> CheckRepositoryAsync(RepositoryRef repo, CancellationToken ct = default)
  {
    var request = GitHubRest.Request(options, HttpMethod.Get, GitHubRest.RepoPath(repo));
    var response = await RestCalls.SendAsync(http, request, GitHubClient.SystemName, $"Repository {repo}", ct);
    var found = await RestCalls.ReadAsync<GitHubRepository>(response, GitHubClient.SystemName, ct);
    return $"repository {found.FullName ?? repo.ToString()} can be read";
  }

  /// <summary>
  /// <c>GET /repos/{owner}/{repo}/actions/workflows/{workflow_id}</c> ("Get a workflow", the file name
  /// as the id): the AI workflow is in the repository, the token may see it and it is not disabled.
  /// </summary>
  public async Task<string> CheckWorkflowAsync(RepositoryRef repo, string workflow, CancellationToken ct = default)
  {
    var request = GitHubRest.Request(options, HttpMethod.Get, $"{GitHubRest.RepoPath(repo)}/actions/workflows/{RestCalls.Segment(workflow)}");
    var response = await RestCalls.SendAsync(http, request, GitHubClient.SystemName, $"Workflow {workflow} in {repo}", ct);
    var found = await RestCalls.ReadAsync<GitHubWorkflow>(response, GitHubClient.SystemName, ct);
    // E.g. disabled_manually or disabled_inactivity: a dispatch would not start a run.
    return found.State is null or "active"
      ? $"workflow {found.Path ?? workflow} is active"
      : throw new ConnectorException(GitHubClient.SystemName, null, $"workflow {found.Path ?? workflow} is {found.State}");
  }
}
