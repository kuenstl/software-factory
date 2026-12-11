using Factory.Connectors.Http;
using Factory.Core.Ports;

namespace Factory.Connectors.GitHub;

/// <summary>
/// Reads GitHub issues as refinement context (REQ-037) over the REST API; read-only. The token is the
/// orchestrator's GitHub token (<see cref="BearerTokenHandler"/>). Endpoints in docs/api-notes/github.md.
/// </summary>
public sealed class GitHubIssuesClient(HttpClient http, GitHubOptions options) : IGitHubIssues
{
  public async Task<GitHubIssue?> GetIssueAsync(RepositoryRef repository, int number, CancellationToken ct = default)
  {
    var path = $"{GitHubRest.RepoPath(repository)}/issues/{number}";
    // UNVERIFIED: 410 Gone (a deleted issue) is read as an error, not as null; only 404 is documented to mean "not there or not readable".
    var response = await RestCalls.SendOrNullAsync(http, GitHubRest.Request(options, HttpMethod.Get, path), GitHubClient.SystemName, ct);
    if (response is null)
    {
      return null;
    }

    var issue = await RestCalls.ReadAsync<GitHubIssueDto>(response, GitHubClient.SystemName, ct);
    var comments = new List<IssueComment>();
    for (var page = 1; ; page++)
    {
      var request = GitHubRest.Request(options, HttpMethod.Get, $"{path}/comments?per_page={options.PageSize}&page={page}");
      var entries = await RestCalls.ReadAsync<List<GitHubComment>>(
        await RestCalls.SendAsync(http, request, GitHubClient.SystemName, $"Issue {repository}#{number}", ct), GitHubClient.SystemName, ct);
      comments.AddRange(entries.Select(c => new IssueComment(c.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), c.User?.Login ?? "", c.Body, c.CreatedAt)));
      if (entries.Count < options.PageSize)
      {
        break;
      }
    }

    return new GitHubIssue(repository, issue.Number, issue.Title, issue.Body ?? "", issue.State, comments);
  }
}
