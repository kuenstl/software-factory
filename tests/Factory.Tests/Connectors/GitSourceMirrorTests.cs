using Factory.Connectors.Bitbucket;
using Factory.Connectors.Git;
using Factory.Tests.Support;

namespace Factory.Tests.Connectors;

/// <summary>
/// REQ-021: the source mirror against a local bare repository that stands in for Bitbucket.
/// Each test has its own remote and mirror.
/// </summary>
public sealed class GitSourceMirrorTests : IAsyncLifetime
{
  private readonly TempDirectory _temp = new();
  private DemoRemote _remote = null!;
  private GitSourceMirror _mirror = null!;
  private string _folder = "";

  public async Task InitializeAsync()
  {
    _remote = await DemoRemote.CreateAsync(_temp.Path);
    _folder = Path.Combine(_temp.Path, "data", "mirror");
    _mirror = new GitSourceMirror(_remote.Path, _folder, new StaticSecrets("token-9f2a"), new BitbucketOptions(), "Bitbucket");
  }

  public Task DisposeAsync()
  {
    _temp.Dispose();
    return Task.CompletedTask;
  }

  [Fact]
  public async Task RefreshAsync_WhenTheMirrorDoesNotExist_ShouldFetchTheBranchAndCheckOutItsHead()
  {
    var snapshot = await _mirror.RefreshAsync("main");

    Assert.Equal((_folder, await _remote.HeadAsync()), (snapshot.Path, snapshot.Commit));
    Assert.True(File.Exists(Path.Combine(_folder, "src", "Acme.Thermostat", "Thermostat.cs")));
  }

  [Fact]
  public async Task RefreshAsync_WhenTheBranchMoved_ShouldReturnTheNewHeadAndItsFiles()
  {
    await _mirror.RefreshAsync("main");
    var head = await _remote.CommitFileAsync("docs/new.md", "added by a teammate");

    var snapshot = await _mirror.RefreshAsync("main");

    Assert.Equal(head, snapshot.Commit);
    Assert.Equal("added by a teammate", await File.ReadAllTextAsync(Path.Combine(_folder, "docs", "new.md")));
  }

  [Fact]
  public async Task RefreshAsync_WhenTheWorkingTreeWasChanged_ShouldRestoreTheBranch()
  {
    await _mirror.RefreshAsync("main");
    var thermostat = Path.Combine(_folder, "src", "Acme.Thermostat", "Thermostat.cs");
    var original = await File.ReadAllTextAsync(thermostat);
    await File.WriteAllTextAsync(thermostat, "changed");
    await File.WriteAllTextAsync(Path.Combine(_folder, "stray.txt"), "left behind");

    await _mirror.RefreshAsync("main");

    Assert.Equal(original, await File.ReadAllTextAsync(thermostat));
    Assert.False(File.Exists(Path.Combine(_folder, "stray.txt")));
  }

  [Fact]
  public async Task RefreshAsync_WhenTheBranchDoesNotExist_ShouldFailNamingTheBranch()
  {
    var error = await Assert.ThrowsAsync<InvalidOperationException>(() => _mirror.RefreshAsync("release"));

    Assert.Contains("cannot fetch release", error.Message);
  }

  [Theory]
  [InlineData("--upload-pack=evil")]
  [InlineData("main..x")]
  public async Task RefreshAsync_WhenTheBranchNameIsNotAllowed_ShouldRefuseBeforeRunningGit(string branch)
  {
    await Assert.ThrowsAsync<ArgumentException>(() => _mirror.RefreshAsync(branch));

    Assert.False(Directory.Exists(_folder));
  }

  [Fact]
  public async Task RefreshAsync_WhenTheRepositoryConfiguresAHook_ShouldNotRunIt()
  {
    await _mirror.RefreshAsync("main");
    var marker = Path.Combine(_temp.Path, "hook-ran");
    var hook = Path.Combine(_folder, ".git", "hooks", "post-checkout");
    await File.WriteAllTextAsync(hook, $"#!/bin/sh\ntouch '{marker}'\n");
    if (!OperatingSystem.IsWindows())
    {
      File.SetUnixFileMode(hook, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }

    await _remote.CommitFileAsync("docs/new.md", "x");
    await _mirror.RefreshAsync("main");

    Assert.False(File.Exists(marker));
  }

  [Fact]
  public async Task RefreshAsync_WhileTheMirrorIsHeld_ShouldWaitUntilTheHoldEnds()
  {
    await _mirror.RefreshAsync("main");
    var hold = await _mirror.HoldAsync();
    var head = await _remote.CommitFileAsync("docs/new.md", "pushed while held");

    var refresh = _mirror.RefreshAsync("main");
    var heldTree = File.Exists(Path.Combine(_folder, "docs", "new.md"));
    var finishedWhileHeld = refresh.IsCompleted;
    await hold.DisposeAsync();
    var snapshot = await refresh;

    Assert.Equal((false, false, head), (heldTree, finishedWhileHeld, snapshot.Commit));
  }
}
