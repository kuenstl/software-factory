using Factory.Core.Runs;

namespace Factory.Tests.Runs;

/// <summary>REQ-bzw6: runs whose plans name the same files wait for each other.</summary>
public sealed class FileLanesTests
{
  private static IReadOnlyCollection<string> Files(params string[] paths) => FileLanes.FilesOf(paths);

  [Theory]
  [InlineData("./src/A.cs", "src/A.cs")]
  [InlineData("src\\A.cs", "src/A.cs")]
  [InlineData(" ././src/A.cs ", "src/A.cs")]
  public void Normalize_WhenGivenAPlanPath_ShouldUseSlashesWithoutALeadingDot(string path, string expected) =>
    Assert.Equal(expected, FileLanes.Normalize(path));

  [Fact]
  public void FilesOf_WhenPathsRepeatOrAreEmpty_ShouldKeepEachOnce() =>
    Assert.Equal(["src/A.cs"], Files("src/A.cs", "./src/A.cs", " "));

  [Fact]
  public void WaitsFor_WhenAnotherTicketHoldsAFile_ShouldNameTheHolderAndTheFirstSharedFile()
  {
    var holder = new LaneHolder(7, "ACME-1", Files("src/B.cs", "src/A.cs"), LaneHold.Running);

    var wait = FileLanes.WaitsFor("ACME-2", Files("src/A.cs", "src/B.cs", "src/C.cs"), [holder]);

    Assert.Equal(new LaneWait(holder, "src/A.cs"), wait);
  }

  [Fact]
  public void WaitsFor_WhenTheHolderIsTheSameTicket_ShouldNotWait() =>
    Assert.Null(FileLanes.WaitsFor("ACME-1", Files("src/A.cs"), [new LaneHolder(7, "ACME-1", Files("src/A.cs"), LaneHold.Running)]));

  [Fact]
  public void WaitsFor_WhenNoFileIsShared_ShouldNotWait() =>
    Assert.Null(FileLanes.WaitsFor("ACME-2", Files("src/A.cs"), [new LaneHolder(7, "ACME-1", Files("src/B.cs"), LaneHold.Running)]));

  [Fact]
  public void WaitsFor_WhenTheRunNamesNoFile_ShouldNotWait() =>
    Assert.Null(FileLanes.WaitsFor("ACME-2", [], [new LaneHolder(7, "ACME-1", Files("src/A.cs"), LaneHold.Running)]));

  [Fact]
  public void WaitsFor_WhenSeveralHoldersShareAFile_ShouldTakeTheFirstInOrder()
  {
    var first = new LaneHolder(3, "ACME-1", Files("src/A.cs"), LaneHold.OpenPullRequest, 12);
    var second = new LaneHolder(4, "ACME-3", Files("src/A.cs"), LaneHold.Running);

    Assert.Equal(3, FileLanes.WaitsFor("ACME-2", Files("src/A.cs"), [first, second])!.Holder.RunId);
  }

  [Theory]
  [InlineData(LaneHold.Running, null, "Waits for run 7 (ACME-1) while it runs: both plans change src/A.cs.")]
  [InlineData(LaneHold.OpenPullRequest, 12, "Waits for run 7 (ACME-1) until its pull request #12 is merged or declined: both plans change src/A.cs.")]
  [InlineData(LaneHold.PlannedBefore, null, "Waits for run 7 (ACME-1), planned before it: both plans change src/A.cs.")]
  public void Reason_WhenTheHoldDiffers_ShouldSayWhy(LaneHold hold, int? pullRequest, string expected) =>
    Assert.Equal(expected, new LaneWait(new LaneHolder(7, "ACME-1", Files("src/A.cs"), hold, pullRequest), "src/A.cs").Reason);
}
