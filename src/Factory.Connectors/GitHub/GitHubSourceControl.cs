using Factory.Connectors.Bitbucket;
using Factory.Core.Ports;
using Factory.Core.Secrets;

namespace Factory.Connectors.GitHub;

/// <summary>
/// GitHub repositories and pull requests (REQ-017 AC4). Pushes go through git over HTTPS with the
/// token as HTTP Basic password (<see cref="GitAuth"/>); a pull request's id is its number. A line
/// comment is a review comment on the pull request's head commit, right side.
/// </summary>
public sealed class GitHubSourceControl(HttpClient http, GitHubOptions options, ISecretProvider secrets) : ISourceControl
{
  public static string CloneUrlOf(GitHubOptions options, RepositoryRef repo) =>
    $"{options.GitUrl.TrimEnd('/')}/{Uri.EscapeDataString(repo.ProjectKey)}/{Uri.EscapeDataString(repo.Slug)}.git";

  public async Task<IReadOnlyList<Branch>> ListBranchesAsync(RepositoryRef repo, CancellationToken ct = default)
  {
    var branches = new List<Branch>();
    for (var page = 1; ; page++)
    {
      var batch = await GitHubApi.SendAsync<List<GhBranch>>(http, GitHubApi.Request(HttpMethod.Get, $"{GitHubApi.RepoPath(repo)}/branches?per_page=100&page={page}"), $"Repository {repo}", ct);
      branches.AddRange(batch.Select(b => new Branch(b.Name, b.Commit.Sha)));
      if (batch.Count < 100)
      {
        return branches;
      }
    }
  }

  public async Task<Branch> PushBranchAsync(RepositoryRef repo, string branch, string baseBranch, string patch, string commitMessage, CancellationToken ct = default)
  {
    var token = await secrets.GetSecretAsync(options.TokenSecret, ct);
    var commit = await new GitCliPusher(options.CommitterName, options.CommitterEmail, new GitAuth(options.GitUser))
      .PushAsync(CloneUrlOf(options, repo), token, branch, baseBranch, patch, commitMessage, ct);
    return new Branch(branch, commit);
  }

  public async Task<IReadOnlyList<PullRequest>> ListPullRequestsAsync(RepositoryRef repo, CancellationToken ct = default) =>
    (await GitHubApi.SendAsync<List<GhPull>>(http, GitHubApi.Request(HttpMethod.Get, $"{GitHubApi.RepoPath(repo)}/pulls?state=open&sort=created&direction=desc&per_page=100"), $"Repository {repo}", ct))
      .Select(ToPullRequest).ToList();

  public async Task<PullRequest?> GetPullRequestAsync(RepositoryRef repo, int id, CancellationToken ct = default) =>
    await GitHubApi.SendOrNullAsync<GhPull>(http, GitHubApi.Request(HttpMethod.Get, $"{GitHubApi.RepoPath(repo)}/pulls/{id}"), ct) is { } pull ? ToPullRequest(pull) : null;

  public async Task<PullRequest> CreatePullRequestAsync(RepositoryRef repo, NewPullRequest pullRequest, CancellationToken ct = default) =>
    ToPullRequest(await GitHubApi.SendAsync<GhPull>(http, GitHubApi.Request(HttpMethod.Post, $"{GitHubApi.RepoPath(repo)}/pulls",
      new { title = pullRequest.Title, body = pullRequest.Description, head = pullRequest.FromBranch, @base = pullRequest.ToBranch }), $"Repository {repo}", ct));

  /// <summary>The diff media type of the pull request resource (<c>application/vnd.github.diff</c>).</summary>
  public async Task<string> GetPullRequestDiffAsync(RepositoryRef repo, int id, CancellationToken ct = default)
  {
    using var response = await Http.RestCalls.SendAsync(http, GitHubApi.Request(HttpMethod.Get, $"{GitHubApi.RepoPath(repo)}/pulls/{id}", accept: "application/vnd.github.diff"), GitHubApi.SystemName, $"Pull request #{id}", ct);
    return await response.Content.ReadAsStringAsync(ct);
  }

  public async Task<PullRequestComment> AddPullRequestCommentAsync(RepositoryRef repo, int id, string text, CommentAnchor? anchor, CancellationToken ct = default)
  {
    if (anchor is null)
    {
      var general = await GitHubApi.SendAsync<GhComment>(http, GitHubApi.Request(HttpMethod.Post, $"{GitHubApi.RepoPath(repo)}/issues/{id}/comments", new { body = text }), $"Pull request #{id}", ct);
      return new PullRequestComment(general.Id, general.Body ?? "", general.User?.Login ?? "", null, general.CreatedAt);
    }

    var pull = await GitHubApi.SendAsync<GhPull>(http, GitHubApi.Request(HttpMethod.Get, $"{GitHubApi.RepoPath(repo)}/pulls/{id}"), $"Pull request #{id}", ct);
    var comment = await GitHubApi.SendAsync<GhComment>(http, GitHubApi.Request(HttpMethod.Post, $"{GitHubApi.RepoPath(repo)}/pulls/{id}/comments",
      new { body = text, commit_id = pull.Head.Sha, path = anchor.Path, line = anchor.Line, side = "RIGHT" }), $"Pull request #{id}", ct);
    return new PullRequestComment(comment.Id, comment.Body ?? "", comment.User?.Login ?? "", new CommentAnchor(comment.Path ?? anchor.Path, comment.Line ?? anchor.Line), comment.CreatedAt);
  }

  private static PullRequest ToPullRequest(GhPull p) => new(
    p.Number, p.Title, p.Body ?? "", p.Head.Ref, p.Base.Ref,
    p.State == "open" ? PullRequestState.Open : p.MergedAt is not null ? PullRequestState.Merged : PullRequestState.Declined,
    p.User?.Login ?? "", p.CreatedAt);
}
