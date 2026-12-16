using Factory.Core.Review;

namespace Factory.Tests.Review;

/// <summary>REQ-007 AC15, ADR-h9xg: the lines a finding is about, and whether a later version still has them.</summary>
public sealed class FindingOutcomeTests
{
  private const string File = "one\ntwo\nthree\nfour\nfive\nsix\nseven";

  [Fact]
  public void Snippet_WhenTheLineHasTwoLinesEachSide_ShouldTakeFiveLines() =>
    Assert.Equal("two\nthree\nfour\nfive\nsix", FindingOutcome.Snippet(File, 4));

  [Theory]
  [InlineData(1, "one\ntwo\nthree")]
  [InlineData(7, "five\nsix\nseven")]
  [InlineData(8, "")]
  [InlineData(0, "")]
  public void Snippet_WhenTheLineIsNearAnEndOrOutside_ShouldStopAtTheFile(int line, string expected) =>
    Assert.Equal(expected, FindingOutcome.Snippet(File, line));

  [Fact]
  public void ActedOn_WhenTheLinesMovedDownUnchanged_ShouldBeFalse() =>
    Assert.False(FindingOutcome.ActedOn(FindingOutcome.Snippet(File, 4), "zero\r\n" + File.Replace("\n", "\r\n")));

  [Fact]
  public void ActedOn_WhenALineOfTheSnippetChanged_ShouldBeTrue() =>
    Assert.True(FindingOutcome.ActedOn(FindingOutcome.Snippet(File, 4), File.Replace("five", "FIVE")));

  [Fact]
  public void ActedOn_WhenALineWasAddedInsideTheSnippet_ShouldBeTrue() =>
    Assert.True(FindingOutcome.ActedOn(FindingOutcome.Snippet(File, 4), File.Replace("four\n", "four\nfour and a half\n")));

  [Fact]
  public void ActedOn_WhenOnlyAPartOfALineMatches_ShouldBeTrue() =>
    Assert.True(FindingOutcome.ActedOn("two\nthree", "a two\nthree b"));

  [Fact]
  public void ActedOn_WhenThePullRequestNoLongerChangesTheFile_ShouldBeTrue() =>
    Assert.True(FindingOutcome.ActedOn("two", null));

  [Fact]
  public void ActedOn_WhenTheFindingHasNoSnippet_ShouldBeFalse() =>
    Assert.False(FindingOutcome.ActedOn("", null));
  [Fact]
  public void ActedOn_WhenThePullRequestStillChangesAFileTheReviewDidNotRead_ShouldSayNo() =>
    Assert.False(FindingOutcome.ActedOn("two", "src/linked.cs", new Dictionary<string, string>(), new HashSet<string> { "src/linked.cs" }));

  [Fact]
  public void ActedOn_WhenThePullRequestNoLongerChangesTheFile_ShouldSayYes() =>
    Assert.True(FindingOutcome.ActedOn("two", "src/gone.cs", new Dictionary<string, string>(), new HashSet<string>()));

  [Fact]
  public void ActedOn_WhenTheReviewReadTheFile_ShouldCompareItsLines() =>
    Assert.False(FindingOutcome.ActedOn("two\nthree", "src/a.cs", new Dictionary<string, string> { ["src/a.cs"] = File }, new HashSet<string> { "src/a.cs" }));
}
