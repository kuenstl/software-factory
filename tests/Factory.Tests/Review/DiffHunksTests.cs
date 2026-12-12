using Factory.Core.Ports;
using Factory.Core.Review;

namespace Factory.Tests.Review;

/// <summary>REQ-007 AC12: a finding is anchored on the line as the pull request's diff shows it.</summary>
public class DiffHunksTests
{
  private const string Path = "src/Acme.Thermostat/Thermostat.cs";

  private static readonly IReadOnlyList<DiffHunk> Hunks = DiffHunks.Parse(
    $$"""
    diff --git a/{{Path}} b/{{Path}}
    --- a/{{Path}}
    +++ b/{{Path}}
    @@ -10,3 +10,4 @@ public sealed class Thermostat
       public int Target { get; }
    -  public int Night => 16;
    +  public int Night => 17;
    +  public int Eco => 15;
       public int Day => 21;
    """.Replace("\r", ""));

  [Fact]
  public void AnchorOf_WhenTheLineIsAdded_ShouldAnchorOnAnAddedLine() =>
    Assert.Equal(new CommentAnchor(Path, 11, CommentLineKind.Added), DiffHunks.AnchorOf(Hunks, Path, 11));

  [Fact]
  public void AnchorOf_WhenTheLineIsUnchangedContext_ShouldAnchorOnAContextLine() =>
    Assert.Equal(new CommentAnchor(Path, 13, CommentLineKind.Context), DiffHunks.AnchorOf(Hunks, Path, 13));

  [Fact]
  public void AnchorOf_WhenTheDiffDoesNotShowTheLine_ShouldReturnNull()
  {
    Assert.Null(DiffHunks.AnchorOf(Hunks, Path, 40));
    Assert.Null(DiffHunks.AnchorOf(Hunks, "src/Other.cs", 11));
  }
}
