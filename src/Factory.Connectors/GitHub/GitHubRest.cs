using Factory.Connectors.Http;
using Factory.Core.Ports;

namespace Factory.Connectors.GitHub;

/// <summary>What every GitHub REST request carries (docs/api-notes.md), shared by <see cref="GitHubClient"/> and <see cref="GitHubActionsClient"/>.</summary>
internal static class GitHubRest
{
  public const string Json = "application/vnd.github+json";

  public static HttpRequestMessage Request(GitHubOptions options, HttpMethod method, string path, object? body = null, string accept = Json)
  {
    var request = RestCalls.Request(method, path, body, accept);
    // GitHub rejects requests without a User-Agent.
    request.Headers.UserAgent.ParseAdd("software-factory");
    request.Headers.Add("X-GitHub-Api-Version", options.ApiVersion);
    return request;
  }

  public static string RepoPath(RepositoryRef repo) =>
    $"repos/{RestCalls.Segment(repo.ProjectKey)}/{RestCalls.Segment(repo.Slug)}";
}
