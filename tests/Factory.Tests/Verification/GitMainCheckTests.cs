using Factory.Core.Review;
using Factory.Executors.Verification;
using Factory.Tests.Support;

namespace Factory.Tests.Verification;

/// <summary>REQ-s7r2 AC2, AC3: git checks a pull request's diff against the base branch's head.</summary>
public sealed class GitMainCheckTests : IAsyncLifetime
{
  private const string File = "src/Acme.Thermostat/Thermostat.cs";
  private readonly TempDirectory _work = new();
  private DemoSourceRepository _source = null!;

  public async Task InitializeAsync() => _source = await DemoSourceRepository.CreateAsync();

  public async Task DisposeAsync()
  {
    await _source.DisposeAsync();
    _work.Dispose();
  }

  private string FullPath => Path.Combine(_source.Path, File);

  // The diff of one edit to the base commit, left out of the source repository.
  private async Task<string> PatchAsync(Func<string, string> edit)
  {
    var original = await System.IO.File.ReadAllTextAsync(FullPath);
    await System.IO.File.WriteAllTextAsync(FullPath, edit(original));
    var (_, diff) = await Git.RunAsync(_source.Path, "diff", "--no-color");
    await Git.RunAsync(_source.Path, "checkout", "--", File);
    return diff;
  }

  // A new commit on the source repository's branch, as main moving on.
  private async Task<string> CommitOnMainAsync(string path, Func<string, string> edit)
  {
    var full = Path.Combine(_source.Path, path);
    await System.IO.File.WriteAllTextAsync(full, edit(System.IO.File.Exists(full) ? await System.IO.File.ReadAllTextAsync(full) : ""));
    await Git.RunAsync(_source.Path, "add", "-A");
    await Git.RunAsync(_source.Path, "-c", "user.name=seed", "-c", "user.email=seed@localhost", "commit", "--quiet", "-m", "main moves on");
    var (_, head) = await Git.RunAsync(_source.Path, "rev-parse", "HEAD");
    return head.Trim();
  }

  private Task<MainCheck> CheckAsync(string mainCommit, string patch, string? baseCommit = null) =>
    new GitMainCheck().CheckAsync(_source.Path, baseCommit ?? _source.BaseCommit, mainCommit, patch, Path.Combine(_work.Path, "check"));

  private static string FirstLineChanged(string text, string marker) => marker + "\n" + text;

  [Fact]
  public async Task CheckAsync_WhenMainHasNotMoved_ShouldBeUpToDate()
  {
    var patch = await PatchAsync(t => FirstLineChanged(t, "// pull request"));

    var check = await CheckAsync(_source.BaseCommit, patch);

    Assert.Equal(MainState.UpToDate, check.State);
    Assert.Equal(0, check.CommitsBehind);
  }

  [Fact]
  public async Task CheckAsync_WhenMainChangedAnotherFile_ShouldBeBehindAndMergeCleanly()
  {
    var patch = await PatchAsync(t => FirstLineChanged(t, "// pull request"));
    var main = await CommitOnMainAsync("MAIN-ONLY.md", _ => "main\n");

    var check = await CheckAsync(main, patch);

    Assert.Equal(MainState.BehindClean, check.State);
    Assert.Equal(1, check.CommitsBehind);
    Assert.Equal(main, check.MainCommit);
  }

  [Fact]
  public async Task CheckAsync_WhenMainChangedTheSameLine_ShouldNameTheConflictingFile()
  {
    var patch = await PatchAsync(t => FirstLineChanged(t, "// pull request"));
    var main = await CommitOnMainAsync(File, t => FirstLineChanged(t, "// main"));

    var check = await CheckAsync(main, patch);

    Assert.Equal(MainState.BehindConflicts, check.State);
    Assert.Equal([File], check.Conflicts);
  }

  [Fact]
  public async Task CheckAsync_WhenTheDiffDoesNotApply_ShouldNotCheckAndSayWhy()
  {
    var main = await CommitOnMainAsync("MAIN-ONLY.md", _ => "main\n");
    var patch = "diff --git a/src/Missing.cs b/src/Missing.cs\nindex 1..2 100644\n--- a/src/Missing.cs\n+++ b/src/Missing.cs\n@@ -1,1 +1,1 @@\n-old\n+new\n";

    var check = await CheckAsync(main, patch);

    Assert.Equal(MainState.NotChecked, check.State);
    Assert.Contains("does not apply", check.Reason);
  }

  [Fact]
  public async Task CheckAsync_WhenTheBaseCommitIsUnknown_ShouldNotCheckAndSayWhy()
  {
    var check = await CheckAsync(_source.BaseCommit, "", baseCommit: new string('1', 40));

    Assert.Equal(MainState.NotChecked, check.State);
    Assert.Contains("not in the source mirror", check.Reason);
  }
}
