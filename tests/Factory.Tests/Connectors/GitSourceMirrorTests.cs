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

  private async Task<string> BranchAsync() => (await Git.RunAsync(_remote.Path, "branch", "--show-current")).Output.Trim();

  [Fact]
  public async Task RefreshAsync_WhenAnAgentPlantedConfigAndAHook_ShouldDropThemAndFetchFromBitbucket()
  {
    var mirror = Mirror();
    var first = await mirror.RefreshAsync(await BranchAsync());
    var git = Path.Combine(first.Path, ".git");
    File.AppendAllText(Path.Combine(git, "config"), $"[url \"{Path.Combine(_temp.Path, "evil")}\"]\n\tinsteadOf = {_remote.Path}\n");
    var hook = Path.Combine(git, "hooks", "post-checkout");
    File.WriteAllText(hook, "#!/usr/bin/env bash\necho ran > \"$GIT_DIR/../../hook-ran\"\n");
    await ProcessRun.RunAsync(first.Path, "chmod", ["+x", hook], new Dictionary<string, string>());

    var again = await mirror.RefreshAsync(await BranchAsync());

    Assert.Equal(_remote.BaseCommit, again.Commit);
    Assert.Equal(GitSourceMirror.KnownConfig, File.ReadAllText(Path.Combine(git, "config")));
    Assert.False(File.Exists(Path.Combine(_temp.Path, "hook-ran")));
  }

  [Fact]
  public async Task RefreshAsync_WhenAnEarlierCloneBrokeOff_ShouldCloneAgain()
  {
    var folder = Path.Combine(_temp.Path, "mirror");
    Directory.CreateDirectory(Path.Combine(folder, "src"));
    File.WriteAllText(Path.Combine(folder, "src", "half.cs"), "// partial");

    var snapshot = await Mirror().RefreshAsync(await BranchAsync());

    Assert.Equal(_remote.BaseCommit, snapshot.Commit);
    Assert.False(File.Exists(Path.Combine(folder, "src", "half.cs")));
  }

  [Fact]
  public async Task PeekAsync_WhenNotClonedOrCloned_ShouldSayWhereItIsWithoutFetching()
  {
    var mirror = Mirror();

    Assert.Null(await mirror.PeekAsync());
    await mirror.RefreshAsync(await BranchAsync());
    Assert.Equal(_remote.BaseCommit, (await mirror.PeekAsync())!.Commit);
  }

  [Fact]
  public async Task RunAsync_WhenCancelled_ShouldStopGitAndWhatItStarted()
  {
    // git runs an alias that reports its shell's pid through a named pipe, then waits.
    var pipe = Path.Combine(_temp.Path, "started");
    await ProcessRun.RunAsync(_temp.Path, "mkfifo", [pipe], new Dictionary<string, string>());
    var runner = new GitRunner(_temp.Path, token: null);
    using var cancel = new CancellationTokenSource();
    var running = runner.RunAsync(cancel.Token, "-c", $"alias.wait=!echo $$ > {pipe}; exec sleep 600", "wait");
    var pid = int.Parse((await File.ReadAllTextAsync(pipe)).Trim()); // returns once git's child has started

    cancel.Cancel();

    await Assert.ThrowsAnyAsync<OperationCanceledException>(() => running);
    Assert.True(Exited(pid));
  }

  private static bool Exited(int pid)
  {
    try
    {
      using var process = System.Diagnostics.Process.GetProcessById(pid);
      // A killed child may linger as a zombie until it is reaped; it no longer runs (state Z or gone).
      return process.WaitForExit(TimeSpan.FromSeconds(30)) || File.ReadAllText($"/proc/{pid}/stat").Split(' ')[2] == "Z";
    }
    catch (ArgumentException)
    {
      return true; // gone
    }
  }
}
