using Factory.Executors.Verification;
using Factory.Tests.Support;
using static Factory.Tests.Runs.NightTestData;

namespace Factory.Tests.Verification;

/// <summary>REQ-007 AC8: the reviewer sees the patched files, and nothing a link points to.</summary>
public sealed class GitPatchedFilesTests : IAsyncLifetime
{
  private readonly TempDirectory _work = new();
  private DemoSourceRepository _source = null!;

  public async Task InitializeAsync() => _source = await DemoSourceRepository.CreateAsync();

  public async Task DisposeAsync()
  {
    await _source.DisposeAsync();
    _work.Dispose();
  }

  private Task<IReadOnlyDictionary<string, string>> ReadAsync(string patch) =>
    new GitPatchedFiles().ReadAsync(_source.Path, _source.BaseCommit, patch, Path.Combine(_work.Path, "files"));

  [Fact]
  public async Task ReadAsync_WhenThePatchAddsAFile_ShouldReturnItsContent()
  {
    var files = await ReadAsync(Diff("src/Notes.cs", ["// note"]).Replace("@@ -1,0 +1,1 @@", "@@ -0,0 +1,1 @@").Replace("index 1..2 100644", "new file mode 100644").Replace("--- a/src/Notes.cs", "--- /dev/null"));

    Assert.Equal("// note\n", files["src/Notes.cs"]);
  }

  [Fact]
  public async Task ReadAsync_WhenThePatchCreatesASymbolicLink_ShouldNotReadWhatItPointsTo()
  {
    var secret = Path.Combine(_work.Path, "orchestrator-secret.txt");
    File.WriteAllText(secret, "jira-token-value");
    var patch = $"diff --git a/src/Leak.cs b/src/Leak.cs\nnew file mode 120000\nindex 0000000..1111111\n--- /dev/null\n+++ b/src/Leak.cs\n@@ -0,0 +1 @@\n+{secret}\n\\ No newline at end of file\n";

    var files = await ReadAsync(patch);

    Assert.Empty(files);
  }
}
