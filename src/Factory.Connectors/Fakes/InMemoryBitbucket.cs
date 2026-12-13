using System.Security.Cryptography;
using System.Text;
using Factory.Core.Ports;

namespace Factory.Connectors.Fakes;

/// <summary>The commits of one branch of <see cref="InMemoryBitbucket"/>: the base commit it was pushed on and each commit's patch, oldest first.</summary>
public sealed record BranchCommits(string? BaseCommit, IReadOnlyList<string> Patches);

/// <summary>
/// In-memory Bitbucket Data Center for demo mode and tests: one repository,
/// branches that carry the patches pushed to them, pull requests and their
/// comments. Thread-safe. A branch with more than one commit (a review fix, ADR-wkm7) needs
/// <c>combine</c> to give its pull request one diff against the base.
/// </summary>
public sealed class InMemoryBitbucket : ISourceControl
{
  private readonly object _gate = new();
  private readonly TimeProvider _time;
  private readonly RepositoryRef _repo;
  private readonly Dictionary<string, Branch> _branches = [];
  private readonly Dictionary<string, string> _patches = [];
  private readonly Dictionary<string, string?> _baseCommits = [];
  private readonly Dictionary<string, List<string>> _commits = [];
  private readonly Func<BranchCommits, CancellationToken, Task<string>>? _combine;
  private readonly Dictionary<string, FilesCommit> _files = [];
  private readonly List<PullRequest> _pullRequests = [];
  private readonly Dictionary<int, List<PullRequestComment>> _comments = [];
  private long _nextCommentId = 1;

  /// <param name="combine">
  /// Gives the combined diff of a branch's commits against its base commit (the demo source mirror does it with
  /// git); <c>null</c> refuses a second commit on a branch.
  /// </param>
  public InMemoryBitbucket(TimeProvider time, RepositoryRef repo, string defaultBranch = "main", Func<BranchCommits, CancellationToken, Task<string>>? combine = null)
  {
    _time = time;
    _combine = combine;
    _repo = repo;
    DefaultBranch = defaultBranch;
    _branches[defaultBranch] = new Branch(defaultBranch, CommitId(defaultBranch, ""));
  }

  public string DefaultBranch { get; }

  /// <summary>The second commit a branch was pushed with, or <c>null</c> (REQ-qj87 AC8; tests).</summary>
  public FilesCommit? FilesOf(string branch)
  {
    lock (_gate)
    {
      return _files.GetValueOrDefault(branch);
    }
  }

  /// <summary>The base commit a branch was pushed on, or <c>null</c> (tests).</summary>
  public string? BaseCommitOf(string branch)
  {
    lock (_gate)
    {
      return _baseCommits.GetValueOrDefault(branch);
    }
  }

  public Task<IReadOnlyList<Branch>> ListBranchesAsync(RepositoryRef repo, CancellationToken ct = default)
  {
    lock (_gate)
    {
      RequireRepo(repo);
      IReadOnlyList<Branch> branches = _branches.Values.OrderBy(b => b.Name, StringComparer.Ordinal).ToList();
      return Task.FromResult(branches);
    }
  }

  /// <remarks>The fake keeps no history, so <paramref name="baseCommit"/> is only recorded (<see cref="BaseCommitOf"/>).</remarks>
  public Task<Branch> PushBranchAsync(RepositoryRef repo, string branch, string baseBranch, string patch, string commitMessage, string? baseCommit = null, FilesCommit? files = null, CancellationToken ct = default)
  {
    lock (_gate)
    {
      RequireRepo(repo);
      if (!_branches.ContainsKey(baseBranch))
      {
        throw new InvalidOperationException($"Base branch {baseBranch} does not exist");
      }

      if (_branches.ContainsKey(branch))
      {
        throw new InvalidOperationException($"Branch {branch} already exists");
      }

      var created = new Branch(branch, CommitId(branch, patch + commitMessage + files?.AsNewFilesPatch()));
      _branches[branch] = created;
      _patches[branch] = files is { Files.Count: > 0 } ? patch.TrimEnd('\n') + "\n" + files.AsNewFilesPatch() : patch;
      if (files is not null)
      {
        _files[branch] = files;
      }

      _baseCommits[branch] = baseCommit;
      _commits[branch] = [_patches[branch]];
      return Task.FromResult(created);
    }
  }

  public async Task<Branch> PushCommitAsync(RepositoryRef repo, string branch, string expectedHead, string patch, string commitMessage, CancellationToken ct = default)
  {
    BranchCommits commits;
    lock (_gate)
    {
      RequireRepo(repo);
      commits = RequireHead(branch, expectedHead);
    }

    var after = commits with { Patches = [.. commits.Patches, patch] };
    var combined = _combine is null
      ? throw new InvalidOperationException("This in-memory source control cannot combine a second commit on a branch")
      : await _combine(after, ct);
    lock (_gate)
    {
      // Checked again: another push may have come in while the diff was combined.
      RequireHead(branch, expectedHead);
      var pushed = new Branch(branch, CommitId(branch, expectedHead + patch + commitMessage));
      _branches[branch] = pushed;
      _commits[branch].Add(patch);
      _patches[branch] = combined;
      return pushed;
    }
  }

  /// <summary>Demo helper (not part of the port): the commits of a factory branch, or <c>null</c> for a branch without any (the base branch).</summary>
  public BranchCommits? CommitsOf(string branch)
  {
    lock (_gate)
    {
      return _commits.TryGetValue(branch, out var patches) ? new BranchCommits(_baseCommits.GetValueOrDefault(branch), patches.ToList()) : null;
    }
  }

  private BranchCommits RequireHead(string branch, string expectedHead)
  {
    if (!_branches.TryGetValue(branch, out var current) || !_commits.TryGetValue(branch, out var patches))
    {
      throw new InvalidOperationException($"Branch {branch} does not exist");
    }

    if (current.LatestCommit != expectedHead)
    {
      throw new InvalidOperationException($"The branch changed: {branch} is at {current.LatestCommit}, not at {expectedHead}");
    }

    return new BranchCommits(_baseCommits.GetValueOrDefault(branch), patches.ToList());
  }

  public Task<IReadOnlyList<PullRequest>> ListPullRequestsAsync(RepositoryRef repo, CancellationToken ct = default)
  {
    lock (_gate)
    {
      RequireRepo(repo);
      IReadOnlyList<PullRequest> open = _pullRequests
        .Where(p => p.State == PullRequestState.Open)
        .OrderByDescending(p => p.Id)
        .ToList();
      return Task.FromResult(open);
    }
  }

  /// <summary>Merges or declines a pull request, as a person does in Bitbucket (demo mode and tests, REQ-bzw6).</summary>
  public void SetState(int id, PullRequestState state)
  {
    lock (_gate)
    {
      var index = _pullRequests.FindIndex(p => p.Id == id);
      if (index < 0)
      {
        throw new InvalidOperationException($"Pull request #{id} does not exist");
      }

      _pullRequests[index] = _pullRequests[index] with { State = state };
    }
  }

  public Task<PullRequest?> GetPullRequestAsync(RepositoryRef repo, int id, CancellationToken ct = default)
  {
    lock (_gate)
    {
      RequireRepo(repo);
      return Task.FromResult(_pullRequests.FirstOrDefault(p => p.Id == id));
    }
  }

  public Task<PullRequest> CreatePullRequestAsync(RepositoryRef repo, NewPullRequest pullRequest, CancellationToken ct = default)
  {
    lock (_gate)
    {
      RequireRepo(repo);
      foreach (var name in new[] { pullRequest.FromBranch, pullRequest.ToBranch })
      {
        if (!_branches.ContainsKey(name))
        {
          throw new InvalidOperationException($"Branch {name} does not exist");
        }
      }

      var created = new PullRequest(
        _pullRequests.Count + 1,
        pullRequest.Title,
        pullRequest.Description,
        pullRequest.FromBranch,
        pullRequest.ToBranch,
        PullRequestState.Open,
        FakeIdentity.ServiceAccount,
        _time.GetUtcNow());
      _pullRequests.Add(created);
      _comments[created.Id] = [];
      return Task.FromResult(created);
    }
  }

  public Task<string> GetPullRequestDiffAsync(RepositoryRef repo, int id, CancellationToken ct = default)
  {
    lock (_gate)
    {
      var pullRequest = RequirePullRequest(repo, id);
      return Task.FromResult(_patches.GetValueOrDefault(pullRequest.FromBranch, ""));
    }
  }

  public Task<PullRequestComment> AddPullRequestCommentAsync(RepositoryRef repo, int id, string text, CommentAnchor? anchor, CancellationToken ct = default)
  {
    lock (_gate)
    {
      RequirePullRequest(repo, id);
      var comment = new PullRequestComment(_nextCommentId++, text, FakeIdentity.ServiceAccount, anchor, _time.GetUtcNow());
      _comments[id].Add(comment);
      return Task.FromResult(comment);
    }
  }

  /// <summary>Test and demo helper (not part of the port): the comments on a pull request, oldest first.</summary>
  public IReadOnlyList<PullRequestComment> CommentsOf(int pullRequestId)
  {
    lock (_gate)
    {
      return _comments.TryGetValue(pullRequestId, out var comments) ? comments.ToList() : [];
    }
  }

  private void RequireRepo(RepositoryRef repo)
  {
    if (repo != _repo)
    {
      throw new KeyNotFoundException($"Repository {repo} does not exist");
    }
  }

  private PullRequest RequirePullRequest(RepositoryRef repo, int id)
  {
    RequireRepo(repo);
    return _pullRequests.FirstOrDefault(p => p.Id == id) ?? throw new KeyNotFoundException($"Pull request {id} does not exist");
  }

  // Deterministic 40-character commit id, so demo runs and tests are reproducible.
  [System.Diagnostics.CodeAnalysis.SuppressMessage("Security", "CA5350", Justification = "Not security: a git-style commit id for the in-memory fake.")]
  private static string CommitId(string branch, string content) =>
    Convert.ToHexStringLower(SHA1.HashData(Encoding.UTF8.GetBytes(branch + "\n" + content)));
}
