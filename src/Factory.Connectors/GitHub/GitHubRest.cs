using Factory.Connectors.Http;
using Factory.Core.Ports;

namespace Factory.Connectors.GitHub;

/// <summary>What every GitHub REST request carries (docs/api-notes.md), shared by the GitHub clients.</summary>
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

  /// <summary>All comments of the issue at <paramref name="issuePath"/>, page by page.</summary>
  public static async Task<IReadOnlyList<IssueComment>> CommentsAsync(HttpClient http, GitHubOptions options, string issuePath, string what, CancellationToken ct)
  {
    var comments = new List<IssueComment>();
    for (var page = 1; ; page++)
    {
      var request = Request(options, HttpMethod.Get, $"{issuePath}/comments?per_page={options.PageSize}&page={page}");
      var entries = await RestCalls.ReadAsync<List<GitHubComment>>(
        await RestCalls.SendAsync(http, request, GitHubClient.SystemName, what, ct), GitHubClient.SystemName, ct);
      comments.AddRange(entries.Select(ToComment));
      if (entries.Count < options.PageSize)
      {
        return comments;
      }
    }
  }

  public static IssueComment ToComment(GitHubComment comment) =>
    new(comment.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), comment.User?.Login ?? "", comment.Body, comment.CreatedAt);
}
