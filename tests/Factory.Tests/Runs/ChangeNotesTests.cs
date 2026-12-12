using Factory.Core.Execution;
using Factory.Core.Runs;

namespace Factory.Tests.Runs;

/// <summary>REQ-4gb8 AC2: the agent's reasons are kept only for files the patch changes, one each, capped.</summary>
public sealed class ChangeNotesTests
{
  private const string Patch = """
    diff --git a/src/A.cs b/src/A.cs
    --- a/src/A.cs
    +++ b/src/A.cs
    @@ -1 +1 @@
    -old
    +new
    diff --git a/src/Old.cs b/src/New.cs
    similarity index 90%
    rename from src/Old.cs
    rename to src/New.cs
    diff --git a/tests/ATests.cs b/tests/ATests.cs
    new file mode 100644
    --- /dev/null
    +++ b/tests/ATests.cs
    @@ -0,0 +1 @@
    +test

    """;

  [Fact]
  public void Of_WhenANoteNamesAFileThePatchDoesNotChange_ShouldDropIt()
  {
    var notes = ChangeNotes.Of(Patch, [new("src/A.cs", "because"), new("src/Unrelated.cs", "made up")]);

    Assert.Equal(["src/A.cs"], notes.Select(n => n.Path));
  }

  [Fact]
  public void Of_WhenAFileIsNamedTwice_ShouldKeepTheFirstNote()
  {
    var notes = ChangeNotes.Of(Patch, [new("src/A.cs", "first"), new("src/A.cs", "second")]);

    Assert.Equal("first", Assert.Single(notes).Why);
  }

  [Fact]
  public void Of_WhenAFileIsRenamed_ShouldKeepANoteForEitherPath()
  {
    var notes = ChangeNotes.Of(Patch, [new("src/Old.cs", "renamed")]);

    Assert.Equal("src/Old.cs", Assert.Single(notes).Path);
  }

  [Fact]
  public void Of_WhenNotesComeInAnyOrder_ShouldGiveThemInPatchOrder()
  {
    var notes = ChangeNotes.Of(Patch, [new("tests/ATests.cs", "tests"), new("src/A.cs", "code")]);

    Assert.Equal(["src/A.cs", "tests/ATests.cs"], notes.Select(n => n.Path));
  }

  [Fact]
  public void Of_WhenAReasonIsEmpty_ShouldDropIt()
  {
    Assert.Empty(ChangeNotes.Of(Patch, [new("src/A.cs", "   ")]));
  }

  [Fact]
  public void Of_WhenAReasonIsTooLong_ShouldCutItAndMarkTheCut()
  {
    var why = Assert.Single(ChangeNotes.Of(Patch, [new("src/A.cs", new string('x', 800))])).Why;

    Assert.Equal(ChangeNotes.MaxLength, why.Length);
    Assert.EndsWith("…", why);
  }

  [Fact]
  public void Of_WhenTheReasonHasSpaceAround_ShouldTrimItAndThePath()
  {
    var note = Assert.Single(ChangeNotes.Of(Patch, [new ChangeNote(" src/A.cs ", "  why  ")]));

    Assert.Equal(("src/A.cs", "why"), (note.Path, note.Why));
  }
}
