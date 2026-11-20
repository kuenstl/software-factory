using Factory.Core.Configuration;
using Factory.Tests.Support;
using Factory.Web.Hosting;

namespace Factory.Tests.Web;

/// <summary>REQ-010 AC6: which commit of factory/ a run used. Each test has its own repository.</summary>
public sealed class GitConfigVersionSourceTests : IAsyncLifetime
{
  private readonly TempDirectory _temp = new();
  private readonly GitConfigVersionSource _versions = new();
  private string _factory = "";

  public async Task InitializeAsync()
  {
    _factory = Path.Combine(_temp.Path, "factory");
    Directory.CreateDirectory(_factory);
    await File.WriteAllTextAsync(Path.Combine(_factory, "run-types.yaml"), "runTypes: {}\n");
    await File.WriteAllTextAsync(Path.Combine(_temp.Path, "README.md"), "outside factory/\n");
  }

  public Task DisposeAsync()
  {
    _temp.Dispose();
    return Task.CompletedTask;
  }

  [Fact]
  public async Task GetVersionAsync_WhenFolderIsNotInARepository_ShouldBeUnversioned()
  {
    Assert.Equal(IConfigVersionSource.Unversioned, await _versions.GetVersionAsync(_factory));
  }

  [Fact]
  public async Task GetVersionAsync_WhenFolderIsCommitted_ShouldBeTheLastCommitThatTouchedIt()
  {
    var factoryCommit = await CommitAsync("factory", "factory/");
    await File.AppendAllTextAsync(Path.Combine(_temp.Path, "README.md"), "more\n");
    await CommitAsync("readme", "README.md");

    Assert.Equal(factoryCommit, await _versions.GetVersionAsync(_factory));
  }

  [Fact]
  public async Task GetVersionAsync_WhenFolderHasUncommittedChanges_ShouldMarkTheCommitDirty()
  {
    var commit = await CommitAsync("factory", "factory/");
    await File.AppendAllTextAsync(Path.Combine(_factory, "run-types.yaml"), "# edited\n");

    Assert.Equal(commit + IConfigVersionSource.DirtySuffix, await _versions.GetVersionAsync(_factory));
  }

  [Fact]
  public async Task GetVersionAsync_WhenAFileIsAddedButNotCommitted_ShouldMarkTheCommitDirty()
  {
    var commit = await CommitAsync("factory", "factory/");
    await File.WriteAllTextAsync(Path.Combine(_factory, "new.md"), "x");

    Assert.Equal(commit + IConfigVersionSource.DirtySuffix, await _versions.GetVersionAsync(_factory));
  }

  [Fact]
  public async Task GetVersionAsync_WhenOnlyFilesOutsideTheFolderChange_ShouldNotBeDirty()
  {
    var commit = await CommitAsync("all", ".");
    await File.AppendAllTextAsync(Path.Combine(_temp.Path, "README.md"), "edited\n");

    Assert.Equal(commit, await _versions.GetVersionAsync(_factory));
  }

  private async Task<string> CommitAsync(string message, string path)
  {
    if (!Directory.Exists(Path.Combine(_temp.Path, ".git")))
    {
      await Git.RunAsync(_temp.Path, "init", "--quiet");
    }

    await Git.RunAsync(_temp.Path, "add", "--", path);
    await Git.RunAsync(_temp.Path, "-c", "user.name=t", "-c", "user.email=t@localhost", "commit", "--quiet", "-m", message);
    var (_, head) = await Git.RunAsync(_temp.Path, "rev-parse", "HEAD");
    return head.Trim();
  }
}
