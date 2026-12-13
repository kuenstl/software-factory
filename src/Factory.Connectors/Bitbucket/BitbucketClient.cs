using Factory.Connectors.Git;
using Factory.Connectors.Http;
using Factory.Core.Ports;
using Factory.Core.Secrets;

namespace Factory.Connectors.Bitbucket;

/// <summary>
/// Bitbucket Data Center over REST API 1.0 (<c>/rest/api/latest</c>) plus git
/// for pushing (REQ-015). Every endpoint is listed in docs/api-notes/bitbucket.md. REST
/// calls carry an HTTP access token as bearer token (added by
/// <see cref="BearerTokenHandler"/>); pushes hand the same token to
/// <see cref="IGitPusher"/>.
/// </summary>
public sealed class BitbucketClient(HttpClient http, BitbucketOptions options, IGitPusher git, ISecretProvider secrets) : ISourceControl
{
  public const string SystemName = "Bitbucket";

  public async Task<IReadOnlyList<Branch>> ListBranchesAsync(RepositoryRef repo, CancellationToken ct = default)
  {
    var branches = await PagesAsync<BitbucketBranch>(repo, $"{RepoPath(repo)}/branches?orderBy=ALPHABETICAL", ct);
    return branches
      .Select(b => new Branch(b.DisplayId, b.LatestCommit ?? ""))
      .OrderBy(b => b.Name, StringComparer.Ordinal)
      .ToList();
  }

  /// <summary>
  /// The connectivity check of the health page (REQ-008 AC1): <c>GET …/projects/{p}/repos/{r}</c>
  /// (<c>getRepository</c>), so it also proves the token may read the repository.
  /// </summary>
  public async Task<string> CheckRepositoryAsync(RepositoryRef repo, CancellationToken ct = default)
  {
    var response = await RestCalls.SendAsync(http, RestCalls.Request(HttpMethod.Get, RepoPath(repo)), SystemName, $"Repository {repo}", ct);
    var found = await RestCalls.ReadAsync<BitbucketRepository>(response, SystemName, ct);
    return $"repository {found.Project?.Key ?? repo.ProjectKey}/{found.Slug ?? repo.Slug} can be read";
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
    var pullRequests = await PagesAsync<BitbucketPullRequest>(repo, $"{RepoPath(repo)}/pull-requests?state=OPEN&order=NEWEST", ct);
    return pullRequests.Select(ToPullRequest).ToList();
  }

  public async Task<PullRequest?> GetPullRequestAsync(RepositoryRef repo, int id, CancellationToken ct = default)
  {
    var response = await RestCalls.SendOrNullAsync(http, RestCalls.Request(HttpMethod.Get, $"{RepoPath(repo)}/pull-requests/{id}"), SystemName, ct);
    return response is null ? null : ToPullRequest(await RestCalls.ReadAsync<BitbucketPullRequest>(response, SystemName, ct));
  }

  public async Task<PullRequest> CreatePullRequestAsync(RepositoryRef repo, NewPullRequest pullRequest, CancellationToken ct = default)
  {
    var target = new BitbucketRepositoryRef(repo.Slug, new BitbucketProjectRef(repo.ProjectKey));
    var body = new BitbucketNewPullRequest(
      pullRequest.Title,
      Shorten(pullRequest.Description, options.MaxDescriptionLength),
      new BitbucketRef("refs/heads/" + pullRequest.FromBranch, Repository: target),
      new BitbucketRef("refs/heads/" + pullRequest.ToBranch, Repository: target));
    var response = await RestCalls.SendAsync(http, RestCalls.Request(HttpMethod.Post, $"{RepoPath(repo)}/pull-requests", body), SystemName, $"Repository {repo}", ct);
    return ToPullRequest(await RestCalls.ReadAsync<BitbucketPullRequest>(response, SystemName, ct));
  }

  public async Task<string> GetPullRequestDiffAsync(RepositoryRef repo, int id, CancellationToken ct = default)
  {
    var request = RestCalls.Request(HttpMethod.Get, $"{RepoPath(repo)}/pull-requests/{id}.diff", accept: "text/plain");
    using var response = await RestCalls.SendAsync(http, request, SystemName, $"Pull request {id}", ct);
    return GitPrefixes(await response.Content.ReadAsStringAsync(ct));
  }

  /// <summary>
  /// Bitbucket's raw diff names the files <c>src://path</c> and <c>dst://path</c> (seen on Bitbucket 10.5.4,
  /// docs/api-notes/bitbucket.md); the factory reads git's <c>a/path</c> and <c>b/path</c> (REQ-015 AC9).
  /// Only the file header lines before a file's first hunk change, never a line of a hunk.
  /// </summary>
  private static string GitPrefixes(string diff)
  {
    var lines = diff.Split('\n');
    var inHeader = false;
    for (var i = 0; i < lines.Length; i++)
    {
      var line = lines[i];
      if (line.StartsWith("diff --git ", StringComparison.Ordinal))
      {
        inHeader = true;
        lines[i] = line.Replace("diff --git src://", "diff --git a/", StringComparison.Ordinal).Replace(" dst://", " b/", StringComparison.Ordinal);
      }
      else if (line.StartsWith("@@", StringComparison.Ordinal))
      {
        inHeader = false;
      }
      else if (inHeader && line.StartsWith("--- src://", StringComparison.Ordinal))
      {
        lines[i] = "--- a/" + line["--- src://".Length..];
      }
      else if (inHeader && line.StartsWith("+++ dst://", StringComparison.Ordinal))
      {
        lines[i] = "+++ b/" + line["+++ dst://".Length..];
      }
    }

    return string.Join('\n', lines);
  }

  public async Task<PullRequestComment> AddPullRequestCommentAsync(RepositoryRef repo, int id, string text, CommentAnchor? anchor, CancellationToken ct = default)
  {
    // A line comment on an added or context line of the new file (lineType ADDED or CONTEXT, fileType TO).
    // Without diffType and hashes Bitbucket resolves the diff type to EFFECTIVE (documented on this endpoint).
    var body = new BitbucketNewComment(text, anchor is null ? null : new BitbucketAnchor(anchor.Path, anchor.Line, LineType(anchor.Kind), "TO"));
    var response = await RestCalls.SendAsync(http, RestCalls.Request(HttpMethod.Post, $"{RepoPath(repo)}/pull-requests/{id}/comments", body), SystemName, $"Pull request {id}", ct);
    var comment = await RestCalls.ReadAsync<BitbucketComment>(response, SystemName, ct);
    return new PullRequestComment(comment.Id, comment.Text, comment.Author?.Name ?? "", anchor, FromEpoch(comment.CreatedDate));
  }

  /// <summary>
  /// <paramref name="description"/> cut to <paramref name="max"/> characters with a note saying so (REQ-015 AC8),
  /// so a long run report does not make Bitbucket refuse the pull request.
  /// </summary>
  private static string Shorten(string description, int max)
  {
    if (description.Length <= max)
    {
      return description;
    }

    var note = $"\n\n… cut to {max} characters for Bitbucket; the full run report is on the run's page in the factory.";
    var keep = Math.Max(0, max - note.Length);
    // Never cut a surrogate pair in half.
    if (keep > 0 && char.IsHighSurrogate(description[keep - 1]))
    {
      keep--;
    }

    return description[..keep] + note;
  }

  private static string LineType(CommentLineKind kind) => kind == CommentLineKind.Context ? "CONTEXT" : "ADDED";

  /// <summary>The git clone URL of <paramref name="repo"/>, as documented for HTTP access tokens: <c>{base}/scm/{project}/{slug}.git</c>.</summary>
  public string CloneUrl(RepositoryRef repo) =>
    new Uri(options.BaseUri(SystemName), $"scm/{RestCalls.Segment(repo.ProjectKey.ToLowerInvariant())}/{RestCalls.Segment(repo.Slug)}.git").AbsoluteUri;

  private static string RepoPath(RepositoryRef repo) =>
    $"rest/api/latest/projects/{RestCalls.Segment(repo.ProjectKey)}/repos/{RestCalls.Segment(repo.Slug)}";

  private async Task<List<T>> PagesAsync<T>(RepositoryRef repo, string path, CancellationToken ct)
  {
    var values = new List<T>();
    var start = 0;
    while (true)
    {
      var request = RestCalls.Request(HttpMethod.Get, $"{path}&start={start}&limit={options.PageSize}");
      var response = await RestCalls.SendAsync(http, request, SystemName, $"Repository {repo}", ct);
      var page = await RestCalls.ReadAsync<BitbucketPage<T>>(response, SystemName, ct);
      values.AddRange(page.Values);
      if (page.IsLastPage || page.NextPageStart is not { } next)
      {
        return values;
      }

      start = next;
    }
  }

  private static PullRequest ToPullRequest(BitbucketPullRequest pr) => new(
    pr.Id,
    pr.Title,
    pr.Description ?? "",
    pr.FromRef.DisplayId ?? pr.FromRef.Id,
    pr.ToRef.DisplayId ?? pr.ToRef.Id,
    Enum.Parse<PullRequestState>(pr.State, ignoreCase: true),
    pr.Author?.User?.Name ?? "",
    FromEpoch(pr.CreatedDate));

  // The 10.5 spec types createdDate as int64 without a unit; Bitbucket 10.5.4 sends epoch
  // milliseconds (seen in the sandbox, docs/api-notes/bitbucket.md).
  private static DateTimeOffset FromEpoch(long value) => DateTimeOffset.FromUnixTimeMilliseconds(value);
}
