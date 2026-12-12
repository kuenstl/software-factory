using Factory.Connectors.Bitbucket;
using Factory.Connectors.Git;
using Factory.Executors.Fake;
using Factory.Tests.Support;

namespace Factory.Tests.Connectors;

/// <summary>
/// REQ-015: pushing a factory branch with git, against a local bare
/// repository that holds samples/demo-repo on <c>main</c>. Each test has its
/// own repositories.
/// </summary>
public sealed class GitCliPusherTests : IAsyncLifetime
{
  private const string Token = "secret-token-7c1d";
  private readonly TempDirectory _temp = new();
  private readonly GitCliPusher _pusher = new(new BitbucketOptions());
  private string _remote = "";

  public async Task InitializeAsync()
  {
    _remote = Path.Combine(_temp.Path, "remote.git");
    var seed = Path.Combine(_temp.Path, "seed");
    Directory.CreateDirectory(seed);
    Git.CopyDemoRepo(seed);
    await Git.RunAsync(_temp.Path, "init", "--quiet", "--bare", _remote);
    await Git.RunAsync(seed, "init", "--quiet");
    await Git.RunAsync(seed, "add", "-A");
    await Git.RunAsync(seed, "-c", "user.name=seed", "-c", "user.email=seed@localhost", "commit", "--quiet", "-m", "demo repo");
    await Git.RunAsync(seed, "push", "--quiet", _remote, "HEAD:refs/heads/main");
  }

  public Task DisposeAsync()
  {
    _temp.Dispose();
    return Task.CompletedTask;
  }

  [Fact]
  public async Task PushAsync_WhenPatchApplies_ShouldCreateTheBranchWithOneCommitOnTopOfBase()
  {
    var commit = await _pusher.PushAsync(_remote, Token, "factory/ACME-101-1", "main", null, FakeExecutor.LoadPatch("ACME-101")!, "ACME-101 night mode", CancellationToken.None);

    var (_, branchHead) = await Git.RunAsync(_remote, "rev-parse", "refs/heads/factory/ACME-101-1");
    var (_, parent) = await Git.RunAsync(_remote, "rev-parse", "refs/heads/factory/ACME-101-1~1");
    var (_, main) = await Git.RunAsync(_remote, "rev-parse", "refs/heads/main");
    Assert.Equal((commit, main.Trim()), (branchHead.Trim(), parent.Trim()));
  }

  [Fact]
  public async Task PushAsync_WhenPushed_ShouldCommitThePatchedFiles()
  {
    await _pusher.PushAsync(_remote, Token, "factory/ACME-101-1", "main", null, FakeExecutor.LoadPatch("ACME-101")!, "ACME-101 night mode", CancellationToken.None);

    var (_, file) = await Git.RunAsync(_remote, "show", "refs/heads/factory/ACME-101-1:src/Acme.Thermostat/Thermostat.cs");
    Assert.Contains("NightSetback", file);
  }

  [Fact]
  public async Task PushAsync_WhenBranchAlreadyExists_ShouldRefuseAndLeaveItUnchanged()
  {
    await _pusher.PushAsync(_remote, Token, "factory/ACME-101-1", "main", null, FakeExecutor.LoadPatch("ACME-101")!, "first", CancellationToken.None);
    var (_, before) = await Git.RunAsync(_remote, "rev-parse", "refs/heads/factory/ACME-101-1");

    var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
      _pusher.PushAsync(_remote, Token, "factory/ACME-101-1", "main", null, FakeExecutor.LoadPatch("ACME-102")!, "second", CancellationToken.None));

    var (_, after) = await Git.RunAsync(_remote, "rev-parse", "refs/heads/factory/ACME-101-1");
    Assert.Equal(("Branch factory/ACME-101-1 already exists", before), (error.Message, after));
  }

  [Fact]
  public async Task PushAsync_WhenPatchDoesNotApply_ShouldThrowAndPushNothing()
  {
    var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
      _pusher.PushAsync(_remote, Token, "factory/broken", "main", null, "diff --git a/nope.cs b/nope.cs\n--- a/nope.cs\n+++ b/nope.cs\n@@ -1 +1 @@\n-a\n+b\n", "m", CancellationToken.None));

    var (exitCode, _) = await Git.RunAsync(_remote, "rev-parse", "--verify", "--quiet", "refs/heads/factory/broken");
    Assert.Equal((true, 1), (error.Message.StartsWith("The patch does not apply", StringComparison.Ordinal), exitCode));
  }

  [Fact]
  public async Task PushAsync_WhenBaseBranchIsMissing_ShouldThrow()
  {
    var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
      _pusher.PushAsync(_remote, Token, "factory/x", "develop", null, FakeExecutor.LoadPatch("ACME-101")!, "m", CancellationToken.None));

    Assert.StartsWith("Base branch develop cannot be fetched", error.Message);
  }

  [Fact]
  public async Task PushAsync_WhenGitFails_ShouldNeverShowTheToken()
  {
    var missingRemote = Path.Combine(_temp.Path, Token); // the token appears in git's own error text

    var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
      _pusher.PushAsync(missingRemote, Token, "factory/x", "main", null, "", "m", CancellationToken.None));

    Assert.DoesNotContain(Token, error.Message);
  }

  [Fact]
  public async Task PushAsync_WhenTokenIsShortAndBranchExists_ShouldStillReportTheExistingBranch()
  {
    // Masking a one-letter token rewrites git's output; the refusal must be recognised before masking.
    await _pusher.PushAsync(_remote, "t", "factory/ACME-101-1", "main", null, FakeExecutor.LoadPatch("ACME-101")!, "first", CancellationToken.None);

    var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
      _pusher.PushAsync(_remote, "t", "factory/ACME-101-1", "main", null, FakeExecutor.LoadPatch("ACME-102")!, "second", CancellationToken.None));

    Assert.Equal("Branch factory/ACME-101-1 already exists", error.Message);
  }

  [Fact]
  public async Task PushAsync_WhenTheBaseCommitIsBehindTheTip_ShouldCommitOnTheVerifiedCommit()
  {
    var (_, verified) = await Git.RunAsync(_remote, "rev-parse", "refs/heads/main");
    await AdvanceMainAsync();

    var commit = await _pusher.PushAsync(_remote, Token, "factory/ACME-101-1", "main", verified.Trim(), FakeExecutor.LoadPatch("ACME-101")!, "ACME-101 night mode", CancellationToken.None);

    var (_, parent) = await Git.RunAsync(_remote, "rev-parse", "refs/heads/factory/ACME-101-1~1");
    var (_, head) = await Git.RunAsync(_remote, "rev-parse", "refs/heads/factory/ACME-101-1");
    Assert.Equal((verified.Trim(), commit), (parent.Trim(), head.Trim()));
  }

  [Fact]
  public async Task PushAsync_WhenTheBaseCommitIsNotOnTheBranch_ShouldThrowAndPushNothing()
  {
    var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
      _pusher.PushAsync(_remote, Token, "factory/x", "main", "0123456789abcdef0123456789abcdef01234567", FakeExecutor.LoadPatch("ACME-101")!, "m", CancellationToken.None));

    var (exitCode, _) = await Git.RunAsync(_remote, "rev-parse", "--verify", "--quiet", "refs/heads/factory/x");
    Assert.Equal((true, 1), (error.Message.StartsWith("The verified base commit", StringComparison.Ordinal), exitCode));
  }

  [Theory]
  [InlineData("main")]
  [InlineData("0123")]
  [InlineData("--upload-pack=touch")]
  public async Task PushAsync_WhenTheBaseCommitIsNotACommitId_ShouldRejectItBeforeRunningGit(string baseCommit)
  {
    await Assert.ThrowsAsync<ArgumentException>(() => _pusher.PushAsync(_remote, Token, "factory/x", "main", baseCommit, "", "m", CancellationToken.None));
  }

  // Another commit on main after the run's base commit: someone merged while the run went.
  private async Task AdvanceMainAsync()
  {
    var work = Path.Combine(_temp.Path, "advance");
    await Git.RunAsync(_temp.Path, "clone", "--quiet", _remote, work);
    File.WriteAllText(Path.Combine(work, "NOTES.md"), "merged meanwhile\n");
    await Git.RunAsync(work, "add", "NOTES.md");
    await Git.RunAsync(work, "-c", "user.name=seed", "-c", "user.email=seed@localhost", "commit", "--quiet", "-m", "meanwhile");
    await Git.RunAsync(work, "push", "--quiet", "origin", "HEAD:refs/heads/main");
  }

  [Theory]
  [InlineData("-x")]
  [InlineData("factory/../main")]
  [InlineData("factory/x.lock")]
  [InlineData("factory/x y")]
  public async Task PushAsync_WhenBranchNameIsNotAllowed_ShouldRejectItBeforeRunningGit(string branch)
  {
    await Assert.ThrowsAsync<ArgumentException>(() => _pusher.PushAsync(_remote, Token, branch, "main", null, "", "m", CancellationToken.None));
  }

  // ---- Review fixes (REQ-nj7d AC5, ADR-wkm7) ----

  [Fact]
  public async Task PushCommitAsync_WhenTheBranchIsAtTheExpectedHead_ShouldAddOneCommitOnTopOfIt()
  {
    var head = await _pusher.PushAsync(_remote, Token, "factory/ACME-101-1", "main", null, FakeExecutor.LoadPatch("ACME-101", "v1")!, "v1", CancellationToken.None);

    var commit = await _pusher.PushCommitAsync(_remote, Token, "factory/ACME-101-1", head, FakeExecutor.LoadPatch("ACME-101", "fix-review")!, "review fix", CancellationToken.None);

    var (_, branchHead) = await Git.RunAsync(_remote, "rev-parse", "refs/heads/factory/ACME-101-1");
    var (_, parent) = await Git.RunAsync(_remote, "rev-parse", "refs/heads/factory/ACME-101-1~1");
    var (_, file) = await Git.RunAsync(_remote, "show", "refs/heads/factory/ACME-101-1:src/Acme.Thermostat/Thermostat.cs");
    Assert.Equal((commit, head), (branchHead.Trim(), parent.Trim()));
    Assert.Contains("NightEnd = new(6, 0)", file);
  }

  [Fact]
  public async Task PushCommitAsync_WhenTheBranchMovedSinceTheFixStarted_ShouldRefuseAndLeaveItUnchanged()
  {
    var head = await _pusher.PushAsync(_remote, Token, "factory/ACME-101-1", "main", null, FakeExecutor.LoadPatch("ACME-101", "v1")!, "v1", CancellationToken.None);
    var (_, main) = await Git.RunAsync(_remote, "rev-parse", "refs/heads/main");

    var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
      _pusher.PushCommitAsync(_remote, Token, "factory/ACME-101-1", main.Trim(), FakeExecutor.LoadPatch("ACME-101", "fix-review")!, "review fix", CancellationToken.None));

    var (_, after) = await Git.RunAsync(_remote, "rev-parse", "refs/heads/factory/ACME-101-1");
    Assert.StartsWith("The branch changed", error.Message);
    Assert.Equal(head, after.Trim());
  }

  [Fact]
  public async Task PushCommitAsync_WhenTheBranchDoesNotExist_ShouldThrow()
  {
    var (_, main) = await Git.RunAsync(_remote, "rev-parse", "refs/heads/main");

    var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
      _pusher.PushCommitAsync(_remote, Token, "factory/none", main.Trim(), FakeExecutor.LoadPatch("ACME-101", "fix-review")!, "fix", CancellationToken.None));

    Assert.StartsWith("Branch factory/none cannot be fetched", error.Message);
  }

  [Fact]
  public async Task PushCommitAsync_WhenTheExpectedHeadIsNotACommitId_ShouldRefuseBeforeRunningGit()
  {
    await Assert.ThrowsAsync<ArgumentException>(() =>
      _pusher.PushCommitAsync(_remote, Token, "factory/a", "--upload-pack=x", "p", "m", CancellationToken.None));
  }

  [Fact]
  public async Task PushAsync_WhenFilesAreGiven_ShouldAddThemAsASecondCommit()
  {
    // REQ-qj87 AC10: the acceptance scenarios follow the agent's commit.
    var files = new Factory.Core.Ports.FilesCommit("Acceptance scenarios for ACME-101",
      [new() { Path = "tests/Acceptance/Features/ACME-101/night.feature", Content = "Feature: Night\n" }]);

    var commit = await _pusher.PushAsync(_remote, Token, "factory/ACME-101-1", "main", null, FakeExecutor.LoadPatch("ACME-101")!, "ACME-101 night mode", CancellationToken.None, files);

    var (_, log) = await Git.RunAsync(_remote, "log", "--format=%s", "main..refs/heads/factory/ACME-101-1");
    var (_, feature) = await Git.RunAsync(_remote, "show", $"{commit}:tests/Acceptance/Features/ACME-101/night.feature");
    Assert.Equal(["Acceptance scenarios for ACME-101", "ACME-101 night mode"], log.Trim().Split('\n'));
    Assert.Equal("Feature: Night\n", feature);
  }

  [Theory]
  [InlineData("../outside.txt")]
  [InlineData(".git/hooks/post-commit")]
  public async Task PushAsync_WhenAFilePathLeavesTheRepository_ShouldPushNothing(string path)
  {
    var files = new Factory.Core.Ports.FilesCommit("m", [new() { Path = path, Content = "x" }]);

    await Assert.ThrowsAsync<InvalidOperationException>(() =>
      _pusher.PushAsync(_remote, Token, "factory/bad", "main", null, FakeExecutor.LoadPatch("ACME-101")!, "m", CancellationToken.None, files));

    var (exitCode, _) = await Git.RunAsync(_remote, "rev-parse", "--verify", "--quiet", "refs/heads/factory/bad");
    Assert.Equal(1, exitCode);
  }
}
