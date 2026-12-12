using Factory.Core.Guard;

namespace Factory.Tests.Runs;

/// <summary>REQ-012 AC8: the strict diff reader behind the patch guard.</summary>
public class UnifiedDiffTests
{
  [Fact]
  public void Read_WhenAHunkHasNoNewlineAtTheEnd_ShouldKeepTheLinesWithoutAProblem()
  {
    var diff = UnifiedDiff.Read("""
      diff --git a/x.txt b/x.txt
      --- a/x.txt
      +++ b/x.txt
      @@ -1 +1 @@
      -old
      \ No newline at end of file
      +new
      \ No newline at end of file
      """);

    Assert.Empty(diff.Problems);
    var file = Assert.Single(diff.Files);
    Assert.Equal(["new"], file.Added);
    Assert.Equal(["old"], file.Removed);
  }

  [Fact]
  public void TestFiles_WhenAPatchChangesCodeAndTests_ShouldNameOnlyTheTestFilesItKeeps()
  {
    var patch = string.Join("", [
      "diff --git a/src/Schedule.cs b/src/Schedule.cs\n--- a/src/Schedule.cs\n+++ b/src/Schedule.cs\n@@ -1 +1 @@\n-a\n+b\n",
      "diff --git a/tests/ScheduleTests.cs b/tests/ScheduleTests.cs\nnew file mode 100644\n--- /dev/null\n+++ b/tests/ScheduleTests.cs\n@@ -0,0 +1 @@\n+t\n",
      "diff --git a/tests/Old.cs b/tests/New.cs\nsimilarity index 90%\nrename from tests/Old.cs\nrename to tests/New.cs\n",
      "diff --git a/tests/GoneTests.cs b/tests/GoneTests.cs\ndeleted file mode 100644\n--- a/tests/GoneTests.cs\n+++ /dev/null\n@@ -1 +0,0 @@\n-t\n",
    ]);

    Assert.Equal(["tests/ScheduleTests.cs", "tests/Old.cs", "tests/New.cs"], UnifiedDiff.TestFiles(patch));
  }

  [Fact]
  public void Read_WhenAHunkContainsALineOfNoKnownKind_ShouldReportItAndLeaveTheHunk()
  {
    var diff = UnifiedDiff.Read("diff --git a/x b/x\n--- a/x\n+++ b/x\n@@ -1,2 +1,2 @@\n context\n*odd\n");

    Assert.Contains(diff.Problems, p => p.StartsWith("line 6 is not part of a git diff", StringComparison.Ordinal));
  }

  [Fact]
  public void Read_WhenAHunkHasMoreLinesThanItsHeader_ShouldReportIt()
  {
    var diff = UnifiedDiff.Read("diff --git a/x b/x\n--- a/x\n+++ b/x\n@@ -1,1 +1,2 @@\n-x\n-y\n");

    Assert.Contains(diff.Problems, p => p == "line 6: the hunk has more lines than its header says");
  }

  [Fact]
  public void Read_WhenTheLastHunkHasFewerLinesThanItsHeader_ShouldReportIt()
  {
    var diff = UnifiedDiff.Read("diff --git a/x b/x\n--- a/x\n+++ b/x\n@@ -1,3 +1,3 @@\n same");

    Assert.Contains("the last hunk has fewer lines than its header says", diff.Problems);
  }

  [Fact]
  public void Read_WhenOnlyTheModeChanges_ShouldRecordBothModes()
  {
    var file = Assert.Single(UnifiedDiff.Parse("diff --git a/run.sh b/run.sh\nold mode 100644\nnew mode 100755\n"));

    Assert.Equal(["100644", "100755"], file.Modes);
    Assert.False(file.IsRenamed);
  }

  [Fact]
  public void Read_WhenAFileIsRenamed_ShouldUseTheRenameLines()
  {
    var file = Assert.Single(UnifiedDiff.Parse("diff --git a/old.cs b/new.cs\nsimilarity index 100%\nrename from old.cs\nrename to new.cs\n"));

    Assert.True(file.IsRenamed);
    Assert.Equal(("old.cs", "new.cs", "new.cs"), (file.OldPath, file.NewPath, file.Path));
  }

  [Fact]
  public void Read_WhenAFileIsDeleted_ShouldJudgeItByItsOldPath()
  {
    var file = Assert.Single(UnifiedDiff.Parse("diff --git a/gone.cs b/gone.cs\ndeleted file mode 100644\n--- a/gone.cs\n+++ /dev/null\n@@ -1 +0,0 @@\n-x\n"));

    Assert.True(file.IsDeleted);
    Assert.False(file.IsRenamed);
    Assert.Equal("gone.cs", file.Path);
  }

  [Fact]
  public void Read_WhenThePathsAreQuoted_ShouldUndoGitsEscapes()
  {
    var file = Assert.Single(UnifiedDiff.Parse("diff --git \"a/caf\\303\\251 \\\"x\\\".md\" \"b/caf\\303\\251 \\\"x\\\".md\"\nnew file mode 100644\n"));

    Assert.Equal("café \"x\".md", file.NewPath);
  }

  [Theory]
  [InlineData("n", "\n")]
  [InlineData("t", "\t")]
  [InlineData("r", "\r")]
  [InlineData("a", "\a")]
  [InlineData("b", "\b")]
  [InlineData("f", "\f")]
  [InlineData("v", "\v")]
  [InlineData("\\", "\\")]
  public void Read_WhenAQuotedPathHasACharacterEscape_ShouldDecodeIt(string escape, string decoded)
  {
    var file = Assert.Single(UnifiedDiff.Parse($"diff --git a/x b/x\nrename from \"a\\{escape}b\"\nrename to y\n"));

    Assert.Equal($"a{decoded}b", file.OldPath);
  }

  [Fact]
  public void Read_WhenOnlyTheNewPathIsQuoted_ShouldFindTheSecondPath()
  {
    var file = Assert.Single(UnifiedDiff.Parse("diff --git a/plain.md \"b/caf\\303\\251.md\"\n"));

    Assert.Equal(("plain.md", "café.md"), (file.OldPath, file.NewPath));
  }

  [Fact]
  public void Read_WhenTheHeaderHasNoSecondPath_ShouldUseTheOneItHas()
  {
    var file = Assert.Single(UnifiedDiff.Parse("diff --git a/only.md\n"));

    Assert.Equal(("only.md", "only.md"), (file.OldPath, file.NewPath));
  }

  [Fact]
  public void Read_WhenAQuoteIsNeverClosed_ShouldStillReadAPath()
  {
    var file = Assert.Single(UnifiedDiff.Parse("diff --git \"a/open\n"));

    Assert.NotNull(file.OldPath);
  }

  [Fact]
  public void Read_WhenALineOutsideAHunkIsLong_ShouldShortenItInTheProblem()
  {
    var problem = Assert.Single(UnifiedDiff.Read(new string('x', 120)).Problems);

    Assert.EndsWith(new string('x', 80) + "…", problem);
  }

  [Fact]
  public void Read_WhenAHunkContainsAnEmptyLine_ShouldCountItAsContext()
  {
    var diff = UnifiedDiff.Read("diff --git a/x b/x\n--- a/x\n+++ b/x\n@@ -1,2 +1,2 @@\n\n-a\n+b\n");

    Assert.Empty(diff.Problems);
  }
}
