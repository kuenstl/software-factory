namespace Factory.Core.Ports;

/// <summary>
/// Extension point: Bitbucket Data Center as the factory needs it. Ported
/// from agent-pipeline's <c>SourceControl</c> port. Implementations:
/// <c>InMemoryBitbucket</c> (demo, tests); the REST client arrives in milestone 2.
/// </summary>
public interface ISourceControl
{
  Task<IReadOnlyList<Branch>> ListBranchesAsync(RepositoryRef repo, CancellationToken ct = default);

  /// <summary>
  /// Outbound write: creates <paramref name="branch"/> from <paramref name="baseBranch"/> with one
  /// commit that applies <paramref name="patch"/>. Only the orchestrator pushes.
  /// </summary>
  /// <param name="baseCommit">
  /// The commit of <paramref name="baseBranch"/> the patch was verified on; the new commit's parent
  /// (REQ-005, ADR-0018). <c>null</c> uses the branch's tip.
  /// </param>
  /// <param name="files">
  /// A second commit on top of the patch's: the acceptance scenarios and their step definitions (REQ-qj87 AC8).
  /// <c>null</c> pushes the patch's commit only.
  /// </param>
  /// <exception cref="InvalidOperationException">The branch already exists (it is never overwritten), the base branch or commit does not exist, or the patch does not apply.</exception>
  Task<Branch> PushBranchAsync(RepositoryRef repo, string branch, string baseBranch, string patch, string commitMessage, string? baseCommit = null, FilesCommit? files = null, CancellationToken ct = default);

  /// <summary>
  /// Outbound write (REQ-nj7d AC5, ADR-wkm7): adds one commit that applies <paramref name="patch"/> to the existing
  /// <paramref name="branch"/>, whose parent is <paramref name="expectedHead"/>. Pushed only while the branch is still
  /// at <paramref name="expectedHead"/>; never forced. Only the orchestrator pushes.
  /// </summary>
  /// <returns>The branch with its new head.</returns>
  /// <exception cref="InvalidOperationException">
  /// The branch does not exist, it is no longer at <paramref name="expectedHead"/> (the message says "the branch changed"),
  /// or the patch does not apply.
  /// </exception>
  Task<Branch> PushCommitAsync(RepositoryRef repo, string branch, string expectedHead, string patch, string commitMessage, CancellationToken ct = default);

  /// <summary>Open pull requests, newest first.</summary>
  Task<IReadOnlyList<PullRequest>> ListPullRequestsAsync(RepositoryRef repo, CancellationToken ct = default);

  /// <summary>The pull request, or <c>null</c> when it does not exist.</summary>
  Task<PullRequest?> GetPullRequestAsync(RepositoryRef repo, int id, CancellationToken ct = default);

  /// <summary>Outbound write.</summary>
  Task<PullRequest> CreatePullRequestAsync(RepositoryRef repo, NewPullRequest pullRequest, CancellationToken ct = default);

  /// <summary>The pull request's changes as a git-style unified diff (files named <c>a/path</c> and <c>b/path</c>).</summary>
  /// <exception cref="KeyNotFoundException">The pull request does not exist.</exception>
  Task<string> GetPullRequestDiffAsync(RepositoryRef repo, int id, CancellationToken ct = default);

  /// <summary>
  /// Outbound write: a general comment, or a line comment when <paramref name="anchor"/> is set.
  /// An anchor points at a line of the new version of the file that the pull request's diff shows:
  /// an added line or an unchanged context line (<see cref="CommentAnchor.Kind"/>).
  /// </summary>
  /// <exception cref="KeyNotFoundException">The pull request does not exist.</exception>
  Task<PullRequestComment> AddPullRequestCommentAsync(RepositoryRef repo, int id, string text, CommentAnchor? anchor, CancellationToken ct = default);
}

public sealed record RepositoryRef(string ProjectKey, string Slug)
{
  public override string ToString() => $"{ProjectKey}/{Slug}";
}

public sealed record Branch(string Name, string LatestCommit);

public sealed record NewPullRequest(string Title, string Description, string FromBranch, string ToBranch);

public enum PullRequestState
{
  Open,
  Merged,
  Declined,
}

public sealed record PullRequest(
  int Id,
  string Title,
  string Description,
  string FromBranch,
  string ToBranch,
  PullRequestState State,
  string Author,
  DateTimeOffset Created);

/// <summary>Where a line comment sits: the file path in the new version, the line number and what the diff shows on that line.</summary>
public sealed record CommentAnchor(string Path, int Line, CommentLineKind Kind = CommentLineKind.Added);

/// <summary>What the pull request's diff shows on a commented line of the new file version (REQ-007 AC12).</summary>
public enum CommentLineKind
{
  /// <summary>A line the pull request adds (<c>+</c>).</summary>
  Added,

  /// <summary>An unchanged line the diff shows around a change (<c>' '</c>).</summary>
  Context,
}

public sealed record PullRequestComment(long Id, string Text, string Author, CommentAnchor? Anchor, DateTimeOffset Created);
