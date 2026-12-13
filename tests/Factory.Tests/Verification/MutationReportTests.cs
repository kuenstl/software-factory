using System.Text.Json;
using Factory.Core.Verification;
using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;

namespace Factory.Tests.Verification;

/// <summary>REQ-bgg8 AC3, AC5: Stryker's JSON report read into a mutation result; examples and properties.</summary>
public class MutationReportTests
{
  private const string Root = "/work/verify";

  private static readonly string[] Statuses = ["Killed", "Survived", "NoCoverage", "Timeout", "Ignored", "CompileError", "RuntimeError", "Pending"];

  private static string Report(IEnumerable<string> statuses, string file = "/work/verify/src/App/Clock.cs") =>
    JsonSerializer.Serialize(new
    {
      schemaVersion = "2",
      files = new Dictionary<string, object>
      {
        [file] = new { mutants = statuses.Select((s, i) => new { id = $"{i}", mutatorName = "Equality mutation", status = s, location = new { start = new { line = i + 1, column = 1 } } }) },
      },
    });

  [Fact]
  public void Parse_WhenTheReportHasEveryStatus_ShouldCountOnlyThoseThatScore()
  {
    var result = MutationReport.Parse(Report(Statuses), Root);

    Assert.Equal((1, 1, 1, 1), (result.Killed, result.Survived, result.NoCoverage, result.Timeout));
    Assert.Equal(50.0, result.Score);
    Assert.Equal("2 of 4 mutants killed (50%)", result.Describe());
  }

  [Fact]
  public void Parse_WhenMutantsSurvive_ShouldNameThemByRelativeFileLineAndMutator()
  {
    var result = MutationReport.Parse(Report(["Killed", "Survived", "NoCoverage"]), Root);

    Assert.Equal("src/App/Clock.cs:2 Equality mutation survived\nsrc/App/Clock.cs:3 Equality mutation no test covers it", result.Summary);
  }

  [Fact]
  public void Parse_WhenMoreThanTwentySurvive_ShouldNameTwentyAndCountTheRest()
  {
    var result = MutationReport.Parse(Report(Enumerable.Repeat("Survived", 25)), Root);

    var lines = result.Summary.Split('\n');
    Assert.Equal(21, lines.Length);
    Assert.Equal("… and 5 more", lines[^1]);
  }

  [Fact]
  public void Parse_WhenAFileIsOutsideTheCheckout_ShouldKeepItsPath()
  {
    var result = MutationReport.Parse(Report(["Survived"], "/elsewhere/Clock.cs"), Root);

    Assert.StartsWith("/elsewhere/Clock.cs:1 ", result.Summary, StringComparison.Ordinal);
  }

  [Fact]
  public void Parse_WhenAMutantHasNoLocationOrMutator_ShouldStillNameItsFile()
  {
    var json = """{"files":{"/work/verify/A.cs":{"mutants":[{"status":"Survived"}]},"/work/verify/B.cs":{}}}""";

    var result = MutationReport.Parse(json, Root);

    Assert.Equal("A.cs mutation survived", result.Summary);
  }

  [Theory]
  [InlineData("{}")]
  [InlineData("""{"files":[]}""")]
  [InlineData("not json")]
  public void Parse_WhenTheTextIsNotAReport_ShouldThrow(string json)
  {
    Assert.ThrowsAny<JsonException>(() => MutationReport.Parse(json, Root));
  }

  [Fact]
  public void Describe_WhenNothingRan_ShouldGiveTheReason()
  {
    Assert.Equal("not run: no source file changed", MutationResult.NotRun("no source file changed").Describe());
    Assert.Null(MutationResult.NotRun("x").Score);
    Assert.Equal("no mutant to test", new MutationResult(true, 0, 0, 0, 0, "").Describe());
  }

  // Properties: for any mix of statuses, the counts add up and the score is a percentage.

  private static Arbitrary<string[]> StatusLists() => Gen.ListOf(Gen.Elements(Statuses)).Select(l => l.ToArray()).ToArbitrary();

  [Property]
  public Property Parse_ForAnyStatuses_ShouldCountEachScoringStatusOnce() =>
    Prop.ForAll(StatusLists(), statuses =>
    {
      var result = MutationReport.Parse(Report(statuses), Root);
      return result.Killed == statuses.Count(s => s == "Killed")
        && result.Survived == statuses.Count(s => s == "Survived")
        && result.NoCoverage == statuses.Count(s => s == "NoCoverage")
        && result.Timeout == statuses.Count(s => s == "Timeout")
        && result.Counted == statuses.Count(s => s is "Killed" or "Survived" or "NoCoverage" or "Timeout");
    });

  [Property]
  public Property Parse_ForAnyStatuses_ShouldNameEveryUndetectedMutantUpToTheLimit() =>
    Prop.ForAll(StatusLists(), statuses =>
    {
      var undetected = statuses.Count(s => s is "Survived" or "NoCoverage");
      var summary = MutationReport.Parse(Report(statuses), Root).Summary;
      var lines = summary.Length == 0 ? 0 : summary.Split('\n').Length;
      return lines == (undetected > MutationReport.MaxSurvivors ? MutationReport.MaxSurvivors + 1 : undetected);
    });

  [Property]
  public bool Score_ForAnyCounts_ShouldBeAPercentageOrNothing(NonNegativeInt killed, NonNegativeInt survived, NonNegativeInt noCoverage, NonNegativeInt timeout)
  {
    var result = new MutationResult(true, killed.Get, survived.Get, noCoverage.Get, timeout.Get, "");
    return result.Score is { } score
      ? score is >= 0 and <= 100 && result.Counted > 0
      : result.Counted == 0;
  }

  [Property]
  public bool Percent_ForAnyScore_ShouldNeverRoundUpToTheNextWholeNumber(NonNegativeInt detected, PositiveInt extra)
  {
    var counted = detected.Get + extra.Get;
    var score = 100.0 * detected.Get / counted;
    var shown = int.Parse(MutationResult.Percent(score), System.Globalization.CultureInfo.InvariantCulture);
    return shown <= score && score < shown + 1;
  }
}
