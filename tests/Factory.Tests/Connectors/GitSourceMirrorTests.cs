using Factory.Connectors.Bitbucket;
using Factory.Tests.Support;

namespace Factory.Tests.Connectors;

/// <summary>RISK-005: the production source mirror, against a local repository standing in for Bitbucket.</summary>
public sealed class GitSourceMirrorTests : IAsyncLifetime
{
  private DemoSourceRepository _remote = null!;
  private readonly TempDirectory _temp = new();

  public async Task InitializeAsync() => _remote = await DemoSourceRepository.CreateAsync();

  public async Task DisposeAsync()
  {
    await _remote.DisposeAsync();
    _temp.Dispose();
  }

  private GitSourceMirror Mirror(string? token = null) => new(_remote.Path, _ => Task.FromResult(token), Path.Combine(_temp.Path, "mirror"));

  [Fact]
  public async Task RefreshAsync_WhenFirstCalled_ShouldCloneAndCheckOutTheBranch()
  {
    var (_, branch) = await Git.RunAsync(_remote.Path, "branch", "--show-current");

    var snapshot = await Mirror().RefreshAsync(branch.Trim());

    Assert.Equal(_remote.BaseCommit, snapshot.Commit);
    Assert.True(File.Exists(Path.Combine(snapshot.Path, "src", "Acme.Thermostat", "Thermostat.cs")));
  }

  [Fact]
  public async Task RefreshAsync_WhenBitbucketHasANewCommit_ShouldMoveToIt()
  {
    var (_, branch) = await Git.RunAsync(_remote.Path, "branch", "--show-current");
    var mirror = Mirror();
    await mirror.RefreshAsync(branch.Trim());
    File.WriteAllText(Path.Combine(_remote.Path, "NEW.md"), "new");
    await Git.RunAsync(_remote.Path, "add", "-A");
    await Git.RunAsync(_remote.Path, "-c", "user.name=t", "-c", "user.email=t@localhost", "commit", "--quiet", "-m", "new");
    var (_, head) = await Git.RunAsync(_remote.Path, "rev-parse", "HEAD");

    var snapshot = await mirror.RefreshAsync(branch.Trim());

    Assert.Equal(head.Trim(), snapshot.Commit);
    Assert.True(File.Exists(Path.Combine(snapshot.Path, "NEW.md")));
  }

  [Fact]
  public async Task RefreshAsync_WhenAgentsLeftFilesInTheMirror_ShouldRemoveThem()
  {
    var (_, branch) = await Git.RunAsync(_remote.Path, "branch", "--show-current");
    var mirror = Mirror();
    var first = await mirror.RefreshAsync(branch.Trim());
    File.WriteAllText(Path.Combine(first.Path, "stray.txt"), "x");

    await mirror.RefreshAsync(branch.Trim());

    Assert.False(File.Exists(Path.Combine(first.Path, "stray.txt")));
  }

  [Fact]
  public async Task RefreshAsync_WhenUsingAToken_ShouldNotWriteItIntoTheMirror()
  {
    var (_, branch) = await Git.RunAsync(_remote.Path, "branch", "--show-current");

    var snapshot = await Mirror("very-secret-token").RefreshAsync(branch.Trim());

    var gitFiles = Directory.EnumerateFiles(Path.Combine(snapshot.Path, ".git"), "*", SearchOption.TopDirectoryOnly);
    Assert.All(gitFiles, f => Assert.DoesNotContain("very-secret-token", File.ReadAllText(f)));
  }

  [Fact]
  public async Task RefreshAsync_WhenTheBranchNameLooksLikeAnOption_ShouldRefuse() =>
    await Assert.ThrowsAsync<ArgumentException>(() => Mirror().RefreshAsync("--upload-pack=evil"));
}
