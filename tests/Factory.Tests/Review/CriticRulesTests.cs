using Factory.Core.Configuration;
using Factory.Core.Domain;
using Factory.Core.Review;
using Factory.Executors.Fake;

namespace Factory.Tests.Review;

/// <summary>REQ-mj26 AC3, AC6, AC7, AC9: which finding the implementer fixes, which one a person decides, and why.</summary>
public sealed class CriticRulesTests
{
  private static readonly IReadOnlyList<RiskZone> Zones =
  [
    new(["src/**/*Heating*.cs"], ZoneTier.High, "Controls the boiler."),
    new(["src/**/*.cs"], ZoneTier.Medium, "Production code."),
    new(["tests/**"], ZoneTier.Low, "Tests."),
  ];

  private static CriticFinding Finding(string path, FindingSeverity severity = FindingSeverity.Minor, string category = ReviewCategories.BugRisk, FindingConfidence confidence = FindingConfidence.High, int line = 5) =>
    new(path, new ProposedFinding(line, severity, "Reason.", category, confidence));

  [Fact]
  public void Route_WhenTheFileIsInAHighZone_ShouldEscalateWithTheZonesReason()
  {
    var routed = CriticRules.Route(Finding("src/A/BoilerHeating.cs"), Zones);

    Assert.Equal((CriticRoute.Escalate, "in a high-risk zone: Controls the boiler."), (routed.Route, routed.Why));
  }

  [Fact]
  public void Route_WhenTheFindingIsASpecDeviation_ShouldEscalateItAsAQuestionOfIntent()
  {
    var routed = CriticRules.Route(Finding("src/A.cs", FindingSeverity.Major, ReviewCategories.SpecDeviation), Zones);

    Assert.Equal((CriticRoute.Escalate, CriticRules.AboutSpec), (routed.Route, routed.Why));
  }

  [Theory]
  [InlineData(FindingSeverity.Minor, FindingConfidence.Medium, CriticRoute.Fix)]
  [InlineData(FindingSeverity.Critical, FindingConfidence.High, CriticRoute.Fix)]
  [InlineData(FindingSeverity.Info, FindingConfidence.High, CriticRoute.Note)]
  [InlineData(FindingSeverity.Major, FindingConfidence.Low, CriticRoute.Note)]
  public void Route_WhenTheFindingIsAboutCode_ShouldFixOnlyMinorOrWorseWithMediumOrBetterConfidence(FindingSeverity severity, FindingConfidence confidence, CriticRoute expected)
  {
    var routed = CriticRules.Route(Finding("tests/ATests.cs", severity, ReviewCategories.MissingTests, confidence), Zones);

    Assert.Equal((expected, (string?)null), (routed.Route, routed.Why));
  }

  [Fact]
  public void Route_WhenAMediumZoneFindingIsMissingTests_ShouldGoToTheImplementer()
  {
    Assert.Equal(CriticRoute.Fix, CriticRules.Route(Finding("src/A.cs", category: ReviewCategories.MissingTests), Zones).Route);
  }

  [Theory]
  [InlineData(1, "still reported after 1 round")]
  [InlineData(2, "still reported after 2 rounds")]
  public void StillReported_WhenGivenTheRounds_ShouldCountThem(int rounds, string expected) =>
    Assert.Equal(expected, CriticRules.StillReported(rounds));

  [Fact]
  public void ChangeEscalations_WhenTheRoundOnlyAddsATestCase_ShouldEscalateNothing()
  {
    // The default patch is the v1 patch with the night end fixed and the 05:59 case added.
    Assert.Empty(CriticRules.ChangeEscalations(1, FakeExecutor.LoadPatch("ACME-101", "v1")!, FakeExecutor.LoadPatch("ACME-101")!));
  }

  [Fact]
  public void ChangeEscalations_WhenTheRoundChangesATestLineThePatchAdded_ShouldNameTheTestFile()
  {
    var before = FakeExecutor.LoadPatch("ACME-101")!;
    var after = before.Replace("+    [InlineData(3, 30)]\n", "+    [InlineData(3, 31)]\n", StringComparison.Ordinal);

    var reason = Assert.Single(CriticRules.ChangeEscalations(2, before, after));

    Assert.Equal("round 2 changed tests: tests/Acme.Thermostat.Tests/ThermostatTests.cs", reason);
  }

  [Fact]
  public void ChangeEscalations_WhenTheRoundRemovesALineOfAnExistingTest_ShouldNameTheTestFile()
  {
    const string before = "diff --git a/tests/ATests.cs b/tests/ATests.cs\n--- a/tests/ATests.cs\n+++ b/tests/ATests.cs\n@@ -1,2 +1,3 @@\n x\n+y\n z\n";
    const string after = "diff --git a/tests/ATests.cs b/tests/ATests.cs\n--- a/tests/ATests.cs\n+++ b/tests/ATests.cs\n@@ -1,2 +1,2 @@\n x\n-z\n+y\n";

    Assert.Equal(["round 1 changed tests: tests/ATests.cs"], CriticRules.ChangeEscalations(1, before, after));
  }

  [Fact]
  public void ChangeEscalations_WhenTheRoundRenamesAPublicMethodThePatchAdded_ShouldNameTheDeclaration()
  {
    var before = FakeExecutor.LoadPatch("ACME-101")!;
    var declaration = before.Split('\n').First(l => l.StartsWith("+    public double EffectiveTarget", StringComparison.Ordinal));
    var after = before.Replace(declaration, declaration.Replace("EffectiveTarget", "TargetAt", StringComparison.Ordinal), StringComparison.Ordinal);

    var reason = Assert.Single(CriticRules.ChangeEscalations(1, before, after));

    Assert.StartsWith("round 1 changed a public API: public double EffectiveTarget", reason);
  }

  [Fact]
  public void ChangeEscalations_WhenTheRoundRemovesAPublicDeclarationOfTheBase_ShouldNameIt()
  {
    const string before = "diff --git a/src/A.cs b/src/A.cs\n--- a/src/A.cs\n+++ b/src/A.cs\n@@ -1,2 +1,3 @@\n x\n+y\n z\n";
    const string after = "diff --git a/src/A.cs b/src/A.cs\n--- a/src/A.cs\n+++ b/src/A.cs\n@@ -1,3 +1,3 @@\n x\n-    protected int Count { get; }\n+y\n z\n";

    Assert.Equal(["round 1 changed a public API: protected int Count { get; }"], CriticRules.ChangeEscalations(1, before, after));
  }

  [Fact]
  public void ChangeEscalations_WhenTheRoundPutsATestFileBack_ShouldNameIt()
  {
    const string test = "diff --git a/tests/ATests.cs b/tests/ATests.cs\n--- a/tests/ATests.cs\n+++ b/tests/ATests.cs\n@@ -1,2 +1,3 @@\n x\n+y\n z\n";
    const string code = "diff --git a/src/A.cs b/src/A.cs\n--- a/src/A.cs\n+++ b/src/A.cs\n@@ -1,2 +1,3 @@\n x\n+y\n z\n";

    Assert.Equal(["round 1 changed tests: tests/ATests.cs"], CriticRules.ChangeEscalations(1, code + test, code));
  }

  [Theory]
  [InlineData("src/A.cs", 15, "spec deviation", true)]
  [InlineData("src/A.cs", 13, "spec deviation", true)]
  [InlineData("src/A.cs", 12, "spec deviation", true)]
  [InlineData("src/A.cs", 11, "spec deviation", false)]
  [InlineData("src/A.cs", 14, "bug risk", false)]
  [InlineData("src/B.cs", 14, "spec deviation", false)]
  public void Matches_WhenAFindingIsNearTheEscalation_ShouldMatchWithinTwoLinesOfTheSameFileAndCategory(string path, int line, string category, bool expected)
  {
    var escalation = new Escalation { FilePath = "src/A.cs", Line = 14, Category = "spec deviation", Why = "w" };

    Assert.Equal(expected, CriticRules.Matches(escalation, path, line, category));
  }

  [Fact]
  public void Matches_WhenTheEscalationIsAboutTheRun_ShouldMatchNoFinding() =>
    Assert.False(CriticRules.Matches(CriticRules.EscalationOfRun("round 1 changed tests: t.cs"), "", 0, ""));

  [Fact]
  public void Markdown_WhenGivenFindings_ShouldListThemByFileAndLineOnOneLineEach()
  {
    var findings = new[] { Finding("b.cs", line: 1), new CriticFinding("a.cs", new ProposedFinding(9, FindingSeverity.Major, "Two\nlines.", ReviewCategories.BugRisk)) };

    Assert.Equal("- `a.cs` line 9: Major, bug risk: Two lines.\n- `b.cs` line 1: Minor, bug risk: Reason.\n", CriticRules.Markdown(findings));
  }

  [Theory]
  [InlineData(CriticRules.Reviewed, true)]
  [InlineData(CriticRules.Fixed, true)]
  [InlineData("round 1 changed tests: t.cs", true)]
  [InlineData(CriticRules.Unchanged, false)]
  [InlineData("discarded: the tests failed", false)]
  [InlineData("not reviewed: the reviewer timed out", false)]
  public void WasReviewed_WhenGivenAnOutcome_ShouldBeFalseOnlyForRoundsTheCriticsDidNotSee(string outcome, bool expected) =>
    Assert.Equal(expected, CriticRules.WasReviewed(new CriticRound { Outcome = outcome }));
}
