using Factory.Connectors.Fakes;
using Factory.Core.Ports;
using Factory.Tests.Support;

namespace Factory.Tests.Connectors;

public class InMemoryBitbucketTests
{
  private const string Patch = "diff --git a/x b/x\n";
  private readonly InMemoryBitbucket _bitbucket = DemoData.CreateBitbucket(new FixedTimeProvider());
  private readonly RepositoryRef _repo = DemoData.Repository;

  [Fact]
  public async Task PushBranchAsync_WhenBaseExists_ShouldCreateTheBranchWithADeterministicCommit()
  {
    var first = await _bitbucket.PushBranchAsync(_repo, "factory/ACME-101-1", "main", Patch, "ACME-101 night mode");
    var other = DemoData.CreateBitbucket(new FixedTimeProvider());
    var second = await other.PushBranchAsync(_repo, "factory/ACME-101-1", "main", Patch, "ACME-101 night mode");

    Assert.Equal(first.LatestCommit, second.LatestCommit);
  }

  [Fact]
  public async Task PushBranchAsync_WhenBranchAlreadyExists_ShouldThrow()
  {
    await _bitbucket.PushBranchAsync(_repo, "factory/ACME-101-1", "main", Patch, "m");

    await Assert.ThrowsAsync<InvalidOperationException>(() => _bitbucket.PushBranchAsync(_repo, "factory/ACME-101-1", "main", Patch, "m"));
  }

  [Fact]
  public async Task PushBranchAsync_WhenRepositoryIsUnknown_ShouldThrow()
  {
    await Assert.ThrowsAsync<KeyNotFoundException>(() => _bitbucket.PushBranchAsync(new RepositoryRef("X", "y"), "b", "main", Patch, "m"));
  }

  [Fact]
  public async Task GetPullRequestDiffAsync_WhenPullRequestIsOpen_ShouldReturnThePatchOfItsSourceBranch()
  {
    await _bitbucket.PushBranchAsync(_repo, "factory/ACME-101-1", "main", Patch, "m");
    var pr = await _bitbucket.CreatePullRequestAsync(_repo, new NewPullRequest("ACME-101", "report", "factory/ACME-101-1", "main"));

    Assert.Equal(Patch, await _bitbucket.GetPullRequestDiffAsync(_repo, pr.Id));
  }

  [Fact]
  public async Task CreatePullRequestAsync_WhenSourceBranchIsMissing_ShouldThrow()
  {
    await Assert.ThrowsAsync<InvalidOperationException>(() =>
      _bitbucket.CreatePullRequestAsync(_repo, new NewPullRequest("t", "d", "missing", "main")));
  }

  [Fact]
  public async Task AddPullRequestCommentAsync_WhenAnchored_ShouldKeepTheAnchor()
  {
    await _bitbucket.PushBranchAsync(_repo, "factory/ACME-101-1", "main", Patch, "m");
    var pr = await _bitbucket.CreatePullRequestAsync(_repo, new NewPullRequest("t", "d", "factory/ACME-101-1", "main"));

    await _bitbucket.AddPullRequestCommentAsync(_repo, pr.Id, "Major: missing test", new CommentAnchor("src/A.cs", 12));

    Assert.Equal(new CommentAnchor("src/A.cs", 12), Assert.Single(_bitbucket.CommentsOf(pr.Id)).Anchor);
  }

  [Fact]
  public async Task ListPullRequestsAsync_WhenSeveralAreOpen_ShouldReturnNewestFirst()
  {
    await _bitbucket.PushBranchAsync(_repo, "a", "main", Patch, "m");
    await _bitbucket.PushBranchAsync(_repo, "b", "main", Patch, "m");
    await _bitbucket.CreatePullRequestAsync(_repo, new NewPullRequest("A", "", "a", "main"));
    await _bitbucket.CreatePullRequestAsync(_repo, new NewPullRequest("B", "", "b", "main"));

    Assert.Equal(["B", "A"], (await _bitbucket.ListPullRequestsAsync(_repo)).Select(p => p.Title));
  }
}
