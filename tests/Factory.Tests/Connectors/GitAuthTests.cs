using Factory.Connectors.Bitbucket;
using Factory.Tests.Support;

namespace Factory.Tests.Connectors;

/// <summary>REQ-017 AC4, AC5: git authentication for GitHub and the bundle branch.</summary>
public sealed class GitAuthTests : IDisposable
{
  private readonly TempDirectory _temp = new();

  public void Dispose() => _temp.Dispose();

  [Fact]
  public void Header_WhenBasic_ShouldSendTheTokenAsPassword() =>
    Assert.Equal("Authorization: Basic " + Convert.ToBase64String("x-access-token:tok"u8.ToArray()), new GitAuth("x-access-token").Header("tok"));

  [Fact]
  public void Header_WhenBearer_ShouldStayAsBitbucketDocumentsIt() => Assert.Equal("Authorization: Bearer tok", GitAuth.Bearer.Header("tok"));

  [Fact]
  public async Task PushFilesAsync_WhenTheBranchIsNew_ShouldPushABranchWithOnlyTheFiles()
  {
    var remote = Path.Combine(_temp.Path, "remote.git");
    await Git.RunAsync(_temp.Path, "init", "--quiet", "--bare", remote);
    var pusher = new GitCliPusher("Software Factory", "sf@localhost", new GitAuth("x-access-token"));

    await pusher.PushFilesAsync(remote, token: null, "factory-bundles/run-4", new Dictionary<string, byte[]> { ["bundle.zip"] = [1, 2, 3] }, "bundle", CancellationToken.None);

    var (_, files) = await Git.RunAsync(remote, "ls-tree", "--name-only", "refs/heads/factory-bundles/run-4");
    Assert.Equal("bundle.zip", files.Trim());
  }

  [Fact]
  public async Task PushFilesAsync_WhenTheBranchExists_ShouldRefuseToOverwriteIt()
  {
    var remote = Path.Combine(_temp.Path, "remote.git");
    await Git.RunAsync(_temp.Path, "init", "--quiet", "--bare", remote);
    var pusher = new GitCliPusher("Software Factory", "sf@localhost", GitAuth.Bearer);
    await pusher.PushFilesAsync(remote, null, "factory-bundles/run-4", new Dictionary<string, byte[]> { ["bundle.zip"] = [1] }, "first", CancellationToken.None);

    var error = await Assert.ThrowsAsync<InvalidOperationException>(() => pusher.PushFilesAsync(remote, null, "factory-bundles/run-4", new Dictionary<string, byte[]> { ["bundle.zip"] = [2] }, "second", CancellationToken.None));

    Assert.Contains("already exists", error.Message);
  }

  [Fact]
  public async Task PushFilesAsync_WhenAPathLeavesTheBranch_ShouldRefuse() =>
    await Assert.ThrowsAsync<ArgumentException>(() => new GitCliPusher("a", "b", GitAuth.Bearer)
      .PushFilesAsync(Path.Combine(_temp.Path, "none.git"), null, "x", new Dictionary<string, byte[]> { ["../escape"] = [1] }, "m", CancellationToken.None));
}
