using Factory.Core.Ports;

namespace Factory.Tests.Connectors.Contracts;

/// <summary>
/// REQ-015: what every <see cref="ISourceControl"/> must do. Implementations
/// under test hold <see cref="Repository"/> with a <c>main</c> branch to
/// which <see cref="Patch"/> applies.
/// </summary>
public abstract class SourceControlContract
{
  protected abstract ISourceControl CreateSourceControl();

  protected abstract RepositoryRef Repository { get; }

  protected abstract string Patch { get; }

  /// <summary>A second patch that applies on top of <see cref="Patch"/>: a review fix (REQ-nj7d).</summary>
  protected virtual string FollowUpPatch => """
    diff --git a/REVIEW-FIX.md b/REVIEW-FIX.md
    new file mode 100644
    --- /dev/null
    +++ b/REVIEW-FIX.md
    @@ -0,0 +1 @@
    +Addressed the accepted findings.

    """;

  [Fact]
  public async Task PushCommitAsync_WhenTheBranchIsAtTheExpectedHead_ShouldMoveItAndShowBothChangesInThePullRequest()
  {
    var scm = CreateSourceControl();
    var first = await scm.PushBranchAsync(Repository, "factory/ACME-101-1", "main", Patch, "ACME-101 night mode");
    var pr = await scm.CreatePullRequestAsync(Repository, new NewPullRequest("ACME-101", "", "factory/ACME-101-1", "main"));

    var second = await scm.PushCommitAsync(Repository, "factory/ACME-101-1", first.LatestCommit, FollowUpPatch, "ACME-101 review fix");

    Assert.NotEqual(first.LatestCommit, second.LatestCommit);
    Assert.Contains(await scm.ListBranchesAsync(Repository), b => b == second);
    var diff = await scm.GetPullRequestDiffAsync(Repository, pr.Id);
    Assert.Contains("REVIEW-FIX.md", diff);
    Assert.Contains("Thermostat.cs", diff);
  }

  [Fact]
  public async Task PushCommitAsync_WhenTheBranchMoved_ShouldThrowInvalidOperationAndKeepIt()
  {
    var scm = CreateSourceControl();
    var first = await scm.PushBranchAsync(Repository, "factory/ACME-101-1", "main", Patch, "m");

    var error = await Assert.ThrowsAsync<InvalidOperationException>(() => scm.PushCommitAsync(Repository, "factory/ACME-101-1", new string('0', 40), FollowUpPatch, "fix"));

    Assert.Contains("The branch changed", error.Message);
    Assert.Contains(await scm.ListBranchesAsync(Repository), b => b == first);
  }

  [Fact]
  public async Task PushCommitAsync_WhenTheBranchDoesNotExist_ShouldThrowInvalidOperation()
  {
    await Assert.ThrowsAsync<InvalidOperationException>(() => CreateSourceControl().PushCommitAsync(Repository, "factory/none", new string('0', 40), FollowUpPatch, "fix"));
  }

  [Fact]
  public async Task PushBranchAsync_WhenBaseExists_ShouldListTheNewBranchWithItsCommit()
  {
    var scm = CreateSourceControl();

    var pushed = await scm.PushBranchAsync(Repository, "factory/ACME-101-1", "main", Patch, "ACME-101 night mode");

    Assert.Contains(await scm.ListBranchesAsync(Repository), b => b == pushed);
  }

  [Fact]
  public async Task PushBranchAsync_WhenBranchAlreadyExists_ShouldThrowInvalidOperation()
  {
    var scm = CreateSourceControl();
    await scm.PushBranchAsync(Repository, "factory/ACME-101-1", "main", Patch, "m");

    await Assert.ThrowsAsync<InvalidOperationException>(() => scm.PushBranchAsync(Repository, "factory/ACME-101-1", "main", Patch, "m"));
  }

  [Fact]
  public async Task PushBranchAsync_WhenBaseIsMissing_ShouldThrowInvalidOperation()
  {
    await Assert.ThrowsAsync<InvalidOperationException>(() => CreateSourceControl().PushBranchAsync(Repository, "factory/x", "develop", Patch, "m"));
  }

  [Fact]
  public async Task CreatePullRequestAsync_WhenBranchWasPushed_ShouldOpenItAndListItNewestFirst()
  {
    var scm = CreateSourceControl();
    await scm.PushBranchAsync(Repository, "factory/a", "main", Patch, "m");
    await scm.PushBranchAsync(Repository, "factory/b", "main", Patch, "m");
    await scm.CreatePullRequestAsync(Repository, new NewPullRequest("A", "", "factory/a", "main"));
    var b = await scm.CreatePullRequestAsync(Repository, new NewPullRequest("B", "", "factory/b", "main"));

    var open = await scm.ListPullRequestsAsync(Repository);

    Assert.Equal(["B", "A"], open.Select(p => p.Title));
    Assert.Equal(PullRequestState.Open, b.State);
  }

  [Fact]
  public async Task GetPullRequestAsync_WhenItDoesNotExist_ShouldReturnNull()
  {
    Assert.Null(await CreateSourceControl().GetPullRequestAsync(Repository, 999));
  }

  [Fact]
  public async Task GetPullRequestDiffAsync_WhenItDoesNotExist_ShouldThrowKeyNotFound()
  {
    await Assert.ThrowsAsync<KeyNotFoundException>(() => CreateSourceControl().GetPullRequestDiffAsync(Repository, 999));
  }

  [Fact]
  public async Task GetPullRequestDiffAsync_WhenBranchCarriesThePatch_ShouldContainItsChanges()
  {
    var scm = CreateSourceControl();
    await scm.PushBranchAsync(Repository, "factory/a", "main", Patch, "m");
    var pr = await scm.CreatePullRequestAsync(Repository, new NewPullRequest("A", "", "factory/a", "main"));

    var diff = await scm.GetPullRequestDiffAsync(Repository, pr.Id);

    Assert.Contains("+    public const double NightSetback = 3.0;", diff);
  }

  [Fact]
  public async Task AddPullRequestCommentAsync_WhenAnchored_ShouldReturnTheAnchor()
  {
    var scm = CreateSourceControl();
    await scm.PushBranchAsync(Repository, "factory/a", "main", Patch, "m");
    var pr = await scm.CreatePullRequestAsync(Repository, new NewPullRequest("A", "", "factory/a", "main"));

    var comment = await scm.AddPullRequestCommentAsync(Repository, pr.Id, "Major: missing test", new CommentAnchor("src/Acme.Thermostat/Thermostat.cs", 10));

    Assert.Equal(new CommentAnchor("src/Acme.Thermostat/Thermostat.cs", 10), comment.Anchor);
  }

  [Fact]
  public async Task AddPullRequestCommentAsync_WhenPullRequestDoesNotExist_ShouldThrowKeyNotFound()
  {
    await Assert.ThrowsAsync<KeyNotFoundException>(() => CreateSourceControl().AddPullRequestCommentAsync(Repository, 999, "x", null));
  }
}
