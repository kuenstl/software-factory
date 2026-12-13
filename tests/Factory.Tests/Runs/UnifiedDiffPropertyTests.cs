using Factory.Core.Guard;
using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;

namespace Factory.Tests.Runs;

/// <summary>REQ-bgg8 AC1: the files mutation testing mutates, as examples and as properties over generated patches.</summary>
public class UnifiedDiffPropertyTests
{
  /// <summary>One file of a generated patch.</summary>
  public sealed record PatchFile(string Path, bool Deleted);

  private static readonly string[] Folders = ["src", "src/App", "tests", "test/Unit", "lib/App.Tests", "docs"];
  private static readonly string[] Names = ["Clock", "ClockTests", "ClockTest", "ClockSpec", "Schedule", "Week"];
  private static readonly string[] Extensions = [".cs", ".md", ".feature", ".csproj"];

  private static Arbitrary<PatchFile[]> Patches() =>
    Gen.ListOf(
        from folder in Gen.Elements(Folders)
        from name in Gen.Elements(Names)
        from extension in Gen.Elements(Extensions)
        from deleted in Gen.Elements(false, false, true)
        select new PatchFile($"{folder}/{name}{extension}", deleted))
      .Select(files => files.DistinctBy(f => f.Path).ToArray())
      .ToArbitrary();

  private static string Patch(IEnumerable<PatchFile> files) => string.Concat(files.Select(f => f.Deleted
    ? $"diff --git a/{f.Path} b/{f.Path}\ndeleted file mode 100644\n--- a/{f.Path}\n+++ /dev/null\n@@ -1 +0,0 @@\n-a\n"
    : $"diff --git a/{f.Path} b/{f.Path}\n--- a/{f.Path}\n+++ b/{f.Path}\n@@ -1 +1 @@\n-a\n+b\n"));

  [Fact]
  public void SourceFiles_WhenAPatchChangesCodeTestsAndDocs_ShouldNameOnlyTheCodeItKeeps()
  {
    var patch = Patch([
      new("src/Schedule.cs", false),
      new("tests/ScheduleTests.cs", false),
      new("src/Gone.cs", true),
      new("docs/Schedule.md", false),
      new("src/App/Clock.cs", false),
    ]);

    Assert.Equal(["src/Schedule.cs", "src/App/Clock.cs"], UnifiedDiff.SourceFiles(patch));
  }

  [Fact]
  public void SourceFiles_WhenAFileIsRenamed_ShouldNameItsNewPath()
  {
    const string patch = "diff --git a/src/Old.cs b/src/New.cs\nsimilarity index 90%\nrename from src/Old.cs\nrename to src/New.cs\n";

    Assert.Equal(["src/New.cs"], UnifiedDiff.SourceFiles(patch));
  }

  [Property]
  public Property SourceFiles_ForAnyPatch_ShouldBeTheKeptCSharpFilesThatAreNoTests() =>
    Prop.ForAll(Patches(), files =>
    {
      var expected = files.Where(f => !f.Deleted && f.Path.EndsWith(".cs", StringComparison.Ordinal) && !PatchGuard.IsTestFile(f.Path)).Select(f => f.Path);
      return UnifiedDiff.SourceFiles(Patch(files)).SequenceEqual(expected);
    });

  [Property]
  public Property SourceFiles_ForAnyPatch_ShouldShareNoFileWithTheTestFiles() =>
    Prop.ForAll(Patches(), files =>
    {
      var patch = Patch(files);
      return !UnifiedDiff.SourceFiles(patch).Intersect(UnifiedDiff.TestFiles(patch)).Any();
    });
}
