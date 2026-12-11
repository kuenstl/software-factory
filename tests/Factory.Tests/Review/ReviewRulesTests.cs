using Factory.Core.Configuration;
using Factory.Core.Domain;
using Factory.Core.Review;
using Factory.Executors.Fake;

namespace Factory.Tests.Review;

public class ReviewRulesTests
{
  private static readonly IReadOnlyList<RiskZone> Zones =
  [
    new(["src/**/Safety/**", "src/**/*Heating*.cs"], ZoneTier.High, "Boiler."),
    new(["src/**/*.cs"], ZoneTier.Medium, "Production code."),
  ];

  private static ProposedFinding At(int line, FindingSeverity severity = FindingSeverity.Major, string reason = "r") => new(line, severity, reason, ReviewCategories.BugRisk);

  [Fact]
  public void Parse_WhenGivenTheCannedPatch_ShouldSplitItIntoHunksWithNewLineNumbers()
  {
    var hunks = DiffHunks.Parse(FakeExecutor.LoadPatch("ACME-101")!);

    Assert.Equal(["src/Acme.Thermostat/Thermostat.cs", "src/Acme.Thermostat/Thermostat.cs", "tests/Acme.Thermostat.Tests/ThermostatTests.cs"], hunks.Select(h => h.FilePath));
    Assert.Equal((9, 14), hunks[0].ChangedNewLines);
    Assert.Equal("public sealed class Thermostat", hunks[0].Header);
    Assert.Equal(13, hunks[0].Lines.Single(l => l.Text.Contains("NightEnd")).NewLine);
  }

  [Fact]
  public void Parse_WhenAHunkOnlyRemovesLines_ShouldPointAtTheLineAfterIt()
  {
    var hunk = Assert.Single(DiffHunks.Parse("diff --git a/a.cs b/a.cs\n--- a/a.cs\n+++ b/a.cs\n@@ -3,3 +3,2 @@\n x\n-y\n z\n"));

    Assert.Equal((4, 4), hunk.ChangedNewLines);
  }

  [Theory]
  [InlineData("src/**/*.cs", "src/Acme.Thermostat/Thermostat.cs", true)]
  [InlineData("src/**/*.cs", "src/Top.cs", true)]
  [InlineData("src/**/*Heating*.cs", "src/A/BoilerHeatingControl.cs", true)]
  [InlineData("src/**/Safety/**", "src/A/Safety/Limits/Max.cs", true)]
  [InlineData("**/*.md", "README.md", true)]
  [InlineData("tests/**", "src/Tests.cs", false)]
  [InlineData("src/*.cs", "src/A/B.cs", false)]
  public void IsMatch_WhenGivenAGlobAndAPath_ShouldFollowTheGlobRules(string glob, string path, bool expected) =>
    Assert.Equal(expected, PathGlob.IsMatch(glob, path));

  [Theory]
  [InlineData("diff --git \"a/src/caf\\303\\251.cs\" \"b/src/caf\\303\\251.cs\"\n--- \"a/src/caf\\303\\251.cs\"\n+++ \"b/src/caf\\303\\251.cs\"\n@@ -1 +1 @@\n-a\n+b\n", "src/café.cs")]
  [InlineData("diff --git a/src/My File.cs b/src/My File.cs\n--- a/src/My File.cs\n+++ b/src/My File.cs\n@@ -1 +1 @@\n-a\n+b\n", "src/My File.cs")]
  [InlineData("diff --git a/src/Gone.cs b/src/Gone.cs\ndeleted file mode 100644\n--- a/src/Gone.cs\n+++ /dev/null\n@@ -1 +0,0 @@\n-a\n", "src/Gone.cs")]
  public void Parse_WhenAPathIsQuotedHasSpacesOrIsDeleted_ShouldNameTheFileAsGitDoes(string diff, string path) =>
    Assert.Equal(path, Assert.Single(DiffHunks.Parse(diff)).FilePath);

  [Fact]
  public void Tier_WhenTheReviewerRatesAZoneLower_ShouldKeepTheZonesTier() =>
    Assert.Equal(new TierDecision(RiskTier.Medium, "zone: Production code."), ReviewRules.Tier("src/A.cs", Zones, RiskTier.Low, 3));

  [Fact]
  public void Tier_WhenTheReviewerRatesAZoneHigher_ShouldRaiseItAndSaySo() =>
    Assert.Equal(new TierDecision(RiskTier.High, "reviewer above zone: Production code."), ReviewRules.Tier("src/A.cs", Zones, RiskTier.High, 3));

  [Fact]
  public void Tier_WhenTheReviewerHasNoTier_ShouldUseTheZone() =>
    Assert.Equal(new TierDecision(RiskTier.Medium, "zone: Production code."), ReviewRules.Tier("src/A.cs", Zones, null, 3));

  [Fact]
  public void Tier_WhenTheFirstZoneMatches_ShouldUseItAndNotALaterOne() =>
    Assert.Equal(RiskTier.High, ReviewRules.Tier("src/Boiler/HeatingCurve.cs", Zones, RiskTier.Low, 3).Tier);

  [Theory]
  [InlineData(RiskTier.High, 3, RiskTier.High, "reviewer")]
  [InlineData(null, 41, RiskTier.Medium, "size")]
  [InlineData(null, 40, RiskTier.Low, "size")]
  public void Tier_WhenNoZoneMatches_ShouldTakeTheReviewerThenTheSize(RiskTier? reviewer, int changed, RiskTier tier, string source) =>
    Assert.Equal(new TierDecision(tier, source), ReviewRules.Tier("tools/build.ps1", Zones, reviewer, changed));

  [Fact]
  public void Agree_WhenBothPassesReportNearbyLines_ShouldKeepOneWithTheLowerSeverity()
  {
    var (kept, dropped) = ReviewRules.Agree([At(10, FindingSeverity.Critical, "first")], [At(12, FindingSeverity.Minor, "second")]);

    Assert.Equal(At(10, FindingSeverity.Minor, "first"), Assert.Single(kept));
    Assert.Equal(0, dropped);
  }

  [Fact]
  public void Agree_WhenThePassesAreNotEquallySure_ShouldKeepTheLowerConfidence()
  {
    var (kept, _) = ReviewRules.Agree([At(10) with { Confidence = FindingConfidence.Medium }], [At(11) with { Confidence = FindingConfidence.Low }]);

    Assert.Equal(FindingConfidence.Low, Assert.Single(kept).Confidence);
  }

  [Fact]
  public void Agree_WhenOnlyOnePassReportsAFinding_ShouldDropAndCountIt()
  {
    var (kept, dropped) = ReviewRules.Agree([At(10), At(30)], [At(40)]);

    Assert.Empty(kept);
    Assert.Equal(3, dropped);
  }

  [Fact]
  public void Agree_WhenLinesAreMoreThanTwoApart_ShouldNotMatch() => Assert.Empty(ReviewRules.Agree([At(10)], [At(13)]).Kept);

  [Fact]
  public void SpecSection_WhenARuleSharesWords_ShouldPickThatRule()
  {
    var spec = "# Spec\n\n## Why\n\nSave energy.\n\n## Rules\n\n### Rule 1: The target is lowered at night\n\n- at 23:00 lowered\n\n### Rule 2: Targets outside 5 to 30 °C are rejected\n\n- 4 °C rejected\n\n## Out of scope\n\n- none\n";

    var section = ReviewRules.SpecSection(spec, "+ private static bool IsNight(TimeOnly time) => lowered");

    Assert.StartsWith("### Rule 1: The target is lowered at night", section);
    Assert.DoesNotContain("Rule 2", section);
  }

  [Fact]
  public void SpecSection_WhenNoRuleSharesAWord_ShouldGiveTheWholeRulesSection() =>
    Assert.StartsWith("## Rules", ReviewRules.SpecSection("## Why\n\nx\n\n## Rules\n\n### Rule 1: Alpha\n\n## Out of scope\n", "+ zzz"));

  [Fact]
  public void Signals_WhenProductionCodeChangesWithoutTests_ShouldSaySo()
  {
    var hunk = DiffHunks.Parse(FakeExecutor.LoadPatch("ACME-101")!)[0];

    Assert.Equal(["6 changed lines", "no test changed in this pull request"], ReviewRules.Signals(hunk, ["src/Acme.Thermostat/Thermostat.cs"]));
    Assert.DoesNotContain("no test changed in this pull request", ReviewRules.Signals(hunk, ["src/Acme.Thermostat/Thermostat.cs", "tests/X/XTests.cs"]));
  }

  [Fact]
  public void Parse_WhenAFileIsDeleted_ShouldGiveTheHunkAStartLineInsteadOfFailing()
  {
    var hunk = Assert.Single(DiffHunks.Parse("diff --git a/old.cs b/old.cs\ndeleted file mode 100644\n--- a/old.cs\n+++ /dev/null\n@@ -1,2 +0,0 @@\n-a\n-b\n"));

    Assert.Equal((1, 1), hunk.ChangedNewLines);
  }

  [Fact]
  public void HunkOf_WhenTheReviewOrdersHunksDifferently_ShouldFollowFileAndLine()
  {
    ReviewedHunk[] hunks =
    [
      new() { FilePath = "b.cs", FromLine = 1, ToLine = 5 },
      new() { FilePath = "a.cs", FromLine = 40, ToLine = 50 },
      new() { FilePath = "a.cs", FromLine = 1, ToLine = 10 },
    ];

    Assert.Equal(2, Factory.Web.Hosting.ReviewService.HunkOf(hunks, "a.cs", 8));
    Assert.Equal(1, Factory.Web.Hosting.ReviewService.HunkOf(hunks, "a.cs", 30));
    Assert.Equal(-1, Factory.Web.Hosting.ReviewService.HunkOf(hunks, "gone.cs", 3));
  }
}
