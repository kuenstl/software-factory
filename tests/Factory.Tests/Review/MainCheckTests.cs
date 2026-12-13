using Factory.Core.Review;

namespace Factory.Tests.Review;

/// <summary>REQ-s7r2 AC3: the four answers of the check against main.</summary>
public sealed class MainCheckTests
{
  [Fact]
  public void From_WhenNotBehindAndNoConflict_ShouldBeUpToDate() =>
    Assert.Equal(MainState.UpToDate, MainCheck.From("abc", 0, []).State);

  [Fact]
  public void From_WhenBehindWithoutConflict_ShouldBeBehindClean()
  {
    var check = MainCheck.From("abc", 3, []);

    Assert.Equal(MainState.BehindClean, check.State);
    Assert.Equal(3, check.CommitsBehind);
  }

  [Fact]
  public void From_WhenFilesConflict_ShouldBeBehindConflictsWithTheFiles()
  {
    var check = MainCheck.From("abc", 2, ["src/Program.cs"]);

    Assert.Equal(MainState.BehindConflicts, check.State);
    Assert.Equal(["src/Program.cs"], check.Conflicts);
  }

  [Fact]
  public void NotChecked_WhenCalled_ShouldKeepTheReason()
  {
    var check = MainCheck.NotChecked("abc", "The diff does not apply");

    Assert.Equal(MainState.NotChecked, check.State);
    Assert.Equal("The diff does not apply", check.Reason);
  }

  [Fact]
  public void ConflictsIn_WhenGitListsFilesAfterTheTree_ShouldReturnEachFileOnce()
  {
    var output = "4b825dc642cb6eb9a060e54bf8d69288fbee4904\nsrc/Program.cs\nsrc/Program.cs\nsrc/Startup.cs\n\n";

    Assert.Equal(["src/Program.cs", "src/Startup.cs"], MainCheck.ConflictsIn(output));
  }

  [Fact]
  public void ConflictsIn_WhenOnlyTheTreeIsListed_ShouldBeEmpty() =>
    Assert.Empty(MainCheck.ConflictsIn("4b825dc642cb6eb9a060e54bf8d69288fbee4904\n"));
}
