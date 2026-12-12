using Factory.Connectors.Git;
using Factory.Connectors.Http;
using Factory.Core.Ports;
using Factory.Core.Secrets;

namespace Factory.Connectors.GitHub;

/// <summary>
/// GitHub (github.com or Enterprise Server) over the REST API plus git for pushing (REQ-032). Every
/// endpoint is listed in docs/api-notes/github.md. A <see cref="RepositoryRef"/> is owner and repository name.
/// REST calls carry the token as bearer token (added by <see cref="BearerTokenHandler"/>); pushes hand
/// the same token to <see cref="IGitPusher"/>.
/// </summary>
public sealed class GitHubClient(HttpClient http, GitHubOptions options, IGitPusher git, ISecretProvider secrets) : ISourceControl
{
  public const string SystemName = "GitHub";

  public async Task<IReadOnlyList<Branch>> ListBranchesAsync(RepositoryRef repo, CancellationToken ct = default)
  {
    var branches = await PagesAsync<GitHubBranch>(repo, $"{RepoPath(repo)}/branches?", ct);
    return branches
      .Select(b => new Branch(b.Name, b.Commit.Sha))
      .OrderBy(b => b.Name, StringComparer.Ordinal)
      .ToList();
  }

  public async Task<Branch> PushBranchAsync(RepositoryRef repo, string branch, string baseBranch, string patch, string commitMessage, string? baseCommit = null, FilesCommit? files = null, CancellationToken ct = default)
  {
    var token = await secrets.GetSecretAsync(options.TokenSecret, ct);
    var commit = await git.PushAsync(CloneUrl(repo), token, branch, baseBranch, baseCommit, patch, commitMessage, ct, files);
    return new Branch(branch, commit);
  }

  public async Task<Branch> PushCommitAsync(RepositoryRef repo, string branch, string expectedHead, string patch, string commitMessage, CancellationToken ct = default)
  {
    var token = await secrets.GetSecretAsync(options.TokenSecret, ct);
    var commit = await git.PushCommitAsync(CloneUrl(repo), token, branch, expectedHead, patch, commitMessage, ct);
    return new Branch(branch, commit);
  }

  public async Task<IReadOnlyList<PullRequest>> ListPullRequestsAsync(RepositoryRef repo, CancellationToken ct = default)
  {
    var pullRequests = await PagesAsync<GitHubPullRequest>(repo, $"{RepoPath(repo)}/pulls?state=open&sort=created&direction=desc&", ct);
    return pullRequests.Select(ToPullRequest).ToList();
  }

  public async Task<PullRequest?> GetPullRequestAsync(RepositoryRef repo, int id, CancellationToken ct = default)
  {
    var pullRequest = await GetRawPullRequestAsync(repo, id, ct);
    return pullRequest is null ? null : ToPullRequest(pullRequest);
  }

  public async Task<PullRequest> CreatePullRequestAsync(RepositoryRef repo, NewPullRequest pullRequest, CancellationToken ct = default)
  {
    var body = new GitHubNewPullRequest(pullRequest.Title, pullRequest.Description, pullRequest.FromBranch, pullRequest.ToBranch);
    var response = await RestCalls.SendAsync(http, Request(HttpMethod.Post, $"{RepoPath(repo)}/pulls", body), SystemName, $"Repository {repo}", ct);
    return ToPullRequest(await RestCalls.ReadAsync<GitHubPullRequest>(response, SystemName, ct));
  }

  public async Task<string> GetPullRequestDiffAsync(RepositoryRef repo, int id, CancellationToken ct = default)
  {
    using var response = await RestCalls.SendAsync(http, Request(HttpMethod.Get, $"{RepoPath(repo)}/pulls/{id}", accept: "application/vnd.github.diff"), SystemName, $"Pull request {id}", ct);
    return await response.Content.ReadAsStringAsync(ct);
  }

  public async Task<PullRequestComment> AddPullRequestCommentAsync(RepositoryRef repo, int id, string text, CommentAnchor? anchor, CancellationToken ct = default)
  {
    HttpRequestMessage request;
    if (anchor is null)
    {
      // A comment on the pull request's conversation: every pull request is an issue.
      request = Request(HttpMethod.Post, $"{RepoPath(repo)}/issues/{id}/comments", new GitHubNewIssueComment(text));
    }
    else
    {
      // A review comment on an added or context line (side RIGHT covers both) of the pull request's latest commit.
      var pullRequest = await GetRawPullRequestAsync(repo, id, ct) ?? throw new KeyNotFoundException($"Pull request {id} does not exist");
      request = Request(HttpMethod.Post, $"{RepoPath(repo)}/pulls/{id}/comments", new GitHubNewReviewComment(text, pullRequest.Head.Sha, anchor.Path, anchor.Line, "RIGHT"));
    }

    var response = await RestCalls.SendAsync(http, request, SystemName, $"Pull request {id}", ct);
    var comment = await RestCalls.ReadAsync<GitHubComment>(response, SystemName, ct);
    return new PullRequestComment(comment.Id, comment.Body, comment.User?.Login ?? "", anchor, comment.CreatedAt);
  }

  /// <summary>The git clone URL of <paramref name="repo"/>: <c>{GitUrl}/{owner}/{repo}.git</c>.</summary>
  public string CloneUrl(RepositoryRef repo) =>
    new Uri(options.GitUri(), $"{RestCalls.Segment(repo.ProjectKey)}/{RestCalls.Segment(repo.Slug)}.git").AbsoluteUri;

  private async Task<GitHubPullRequest?> GetRawPullRequestAsync(RepositoryRef repo, int id, CancellationToken ct)
  {
    var response = await RestCalls.SendOrNullAsync(http, Request(HttpMethod.Get, $"{RepoPath(repo)}/pulls/{id}"), SystemName, ct);
    return response is null ? null : await RestCalls.ReadAsync<GitHubPullRequest>(response, SystemName, ct);
  }

  private HttpRequestMessage Request(HttpMethod method, string path, object? body = null, string accept = GitHubRest.Json) =>
    GitHubRest.Request(options, method, path, body, accept);

  private static string RepoPath(RepositoryRef repo) => GitHubRest.RepoPath(repo);

  /// <summary>Reads pages until one has fewer than <c>PageSize</c> entries; <paramref name="path"/> ends with <c>?</c> or <c>&amp;</c>.</summary>
  private async Task<List<T>> PagesAsync<T>(RepositoryRef repo, string path, CancellationToken ct)
  {
    var values = new List<T>();
    for (var page = 1; ; page++)
    {
      var response = await RestCalls.SendAsync(http, Request(HttpMethod.Get, $"{path}per_page={options.PageSize}&page={page}"), SystemName, $"Repository {repo}", ct);
      var entries = await RestCalls.ReadAsync<List<T>>(response, SystemName, ct);
      values.AddRange(entries);
      if (entries.Count < options.PageSize)
      {
        return values;
      }
    }
  }

  private static PullRequest ToPullRequest(GitHubPullRequest pr) => new(
    pr.Number,
    pr.Title,
    pr.Body ?? "",
    pr.Head.Ref,
    pr.Base.Ref,
    pr.State == "open" ? PullRequestState.Open : pr.MergedAt is null ? PullRequestState.Declined : PullRequestState.Merged,
    pr.User?.Login ?? "",
    pr.CreatedAt);
}
