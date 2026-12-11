using Factory.Core.Runs;

namespace Factory.Tests.Runs;

/// <summary>REQ-006 AC8: the files a patch changed outside its approved plan.</summary>
public class UnplannedFilesTests
{
  private const string TwoFiles =
    "diff --git a/src/A.cs b/src/A.cs\n--- a/src/A.cs\n+++ b/src/A.cs\n@@ -1 +1 @@\n-old\n+new\n" +
    "diff --git a/src/B.cs b/src/B.cs\nnew file mode 100644\n--- /dev/null\n+++ b/src/B.cs\n@@ -0,0 +1 @@\n+new\n";

  [Fact]
  public void Of_WhenThePatchStaysInsideThePlan_ShouldFindNone()
  {
    Assert.Empty(UnplannedFiles.Of(TwoFiles, ["src/A.cs", " src/B.cs "]));
  }

  [Fact]
  public void Of_WhenThePatchChangesAFileThePlanDoesNotList_ShouldNameIt()
  {
    Assert.Equal(["src/B.cs"], UnplannedFiles.Of(TwoFiles, ["src/A.cs"]));
  }

  [Fact]
  public void Of_WhenThereAreNoPlanFiles_ShouldFindNone()
  {
    Assert.Empty(UnplannedFiles.Of(TwoFiles, []));
  }

  [Fact]
  public void Of_WhenAPlannedFileIsRenamed_ShouldNameTheNewPathOnly()
  {
    const string rename = "diff --git a/src/Old.cs b/src/New.cs\nsimilarity index 100%\nrename from src/Old.cs\nrename to src/New.cs\n";

    Assert.Equal(["src/New.cs"], UnplannedFiles.Of(rename, ["src/Old.cs"]));
  }

  [Fact]
  public void Of_WhenTheSameFileAppearsTwice_ShouldNameItOnce()
  {
    Assert.Equal(["src/A.cs"], UnplannedFiles.Of(TwoFiles + TwoFiles, ["src/B.cs"]));
  }
}
