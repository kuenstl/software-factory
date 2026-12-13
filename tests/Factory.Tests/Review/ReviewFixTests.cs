using Factory.Core.Domain;
using Factory.Core.Ports;
using Factory.Core.Review;
using Factory.Tests.Support;
using Factory.Web.Hosting;

namespace Factory.Tests.Review;

/// <summary>REQ-nj7d: which findings a review fix takes, what it is told, what guards it, and when the board refuses it.</summary>
public sealed class ReviewFixTests : IDisposable
{
  private readonly FactoryConfigCopy _copy = new();

  public void Dispose() => _copy.Dispose();

  [Fact]
  public void LeftToFix_WhenFindingsHaveEveryStatus_ShouldTakeAcceptedAndPostedOnly()
  {
    var findings = Enum.GetValues<FindingStatus>().Select((s, i) => Finding("a.cs", i + 1, s)).ToList();

    var left = ReviewFix.LeftToFix(findings, new HashSet<int>());

    Assert.Equal([FindingStatus.Accepted, FindingStatus.Posted], left.Select(f => f.Status).Order());
  }

  [Fact]
  public void LeftToFix_WhenAFixRunPushed_ShouldSkipItsFindingsButOfferThoseOfAFailedRun()
  {
    var pushed = Finding("a.cs", 1, FindingStatus.Posted, fixRun: 7);
    var failed = Finding("a.cs", 2, FindingStatus.Accepted, fixRun: 8);

    var left = ReviewFix.LeftToFix([pushed, failed], new HashSet<int> { 7 });

    Assert.Same(failed, Assert.Single(left));
  }

  [Fact]
  public void LeftToFix_WhenFindingsAreUnordered_ShouldOrderThemByFileAndLine()
  {
    var left = ReviewFix.LeftToFix(
      [Finding("b.cs", 1, FindingStatus.Accepted), Finding("a.cs", 9, FindingStatus.Accepted), Finding("a.cs", 2, FindingStatus.Accepted)],
      new HashSet<int>());

    Assert.Equal(["a.cs:2", "a.cs:9", "b.cs:1"], left.Select(f => $"{f.FilePath}:{f.Line}"));
  }

  [Fact]
  public void LeftToFix_WhenAFindingIsAboutTheFactorysAcceptanceFiles_ShouldLeaveItToAPerson()
  {
    // REQ-nj7d AC10: THERMOSTATDEMO-49's review fix changed the feature files and the stored steps, and was rejected.
    string[] acceptance = ["tests/T/Features/KEY-1/", "tests/T/Steps/Generated/KEY1Steps.cs"];
    List<ReviewFinding> findings =
    [
      Finding("src/Thermostat.cs", 3, FindingStatus.Accepted),
      Finding("tests/T/Features/KEY-1/Hidden/boost-hidden.feature", 1, FindingStatus.Accepted),
      Finding("tests/T/Steps/Generated/KEY1Steps.cs", 9, FindingStatus.Posted),
      Finding("tests/T/Steps/BoostSteps.cs", 4, FindingStatus.Accepted),
    ];

    var left = ReviewFix.LeftToFix(findings, new HashSet<int>(), acceptance);
    var people = ReviewFix.OnAcceptanceFiles(findings, new HashSet<int>(), acceptance);

    Assert.Equal(["src/Thermostat.cs", "tests/T/Steps/BoostSteps.cs"], left.Select(f => f.FilePath));
    Assert.Equal(["tests/T/Features/KEY-1/Hidden/boost-hidden.feature", "tests/T/Steps/Generated/KEY1Steps.cs"], people.Select(f => f.FilePath));
  }

  [Fact]
  public void AddedFiles_WhenGivenAPullRequestDiff_ShouldNameOnlyTheFilesItAdds()
  {
    // REQ-nj7d AC12: a review fix may remove assertions from tests the pull request added, not from older ones.
    var diff = Runs.NightTestData.Diff("tests/T/Steps/BoostSteps.cs", ["Assert.True(x);"]).Replace("--- a/tests/T/Steps/BoostSteps.cs", "new file mode 100644\n--- /dev/null", StringComparison.Ordinal)
      + Runs.NightTestData.Diff("tests/T/ThermostatTests.cs", ["// more"]);

    Assert.Equal(["tests/T/Steps/BoostSteps.cs"], ReviewFix.AddedFiles(diff));
  }

  [Fact]
  public void Markdown_WhenAReasonSpansLines_ShouldGiveOneBulletPerFinding()
  {
    var finding = Finding("src/A.cs", 12, FindingStatus.Accepted);
    finding.Reason = "First line\nsecond line";

    Assert.Equal("- `src/A.cs` line 12: Major, missing tests: First line second line\n", ReviewFix.Markdown([finding]));
  }

  [Fact]
  public async Task GuardRules_WhenTheOpenerProtectsOtherPaths_ShouldProtectBoth()
  {
    var config = (await _copy.LoadAsync()).RequireValid();
    var fix = config.RunTypes["fix-review"] with { ProtectedPaths = ["a/**", "b/**"] };
    var opener = config.RunTypes["implement-ticket"] with { ProtectedPaths = ["b/**", "c/**"] };

    Assert.Equal(["a/**", "b/**", "c/**"], ReviewFix.GuardRules(fix, opener).ProtectedPaths);
    Assert.Same(fix, ReviewFix.GuardRules(fix, null));
  }

  [Fact]
  public void FixRefusal_WhenNoRunTypeIsNamed_ShouldSaySo() =>
    Assert.Equal("run-types.yaml names no reviewFixRunType", Entry(offered: false).FixRefusal);

  [Fact]
  public void FixRefusal_WhenTheFactoryHasNoRun_ShouldSaySo() =>
    Assert.Equal("The factory has no run of pull request #4", Entry(noRun: true).FixRefusal);

  [Fact]
  public void FixRefusal_WhenAFixRunIsRunning_ShouldNameIt() =>
    Assert.Equal("Review fix run 9 of pull request #4 is still running", Entry(fixRuns: [new Run { Id = 9, Status = RunStatus.Running }]).FixRefusal);

  [Fact]
  public void FixRefusal_WhenNothingIsAccepted_ShouldSaySo() =>
    Assert.Equal("Pull request #4 has no accepted finding left to fix", Entry(findings: [Finding("a.cs", 1, FindingStatus.Open)]).FixRefusal);

  [Fact]
  public void FixRefusal_WhenTheLastFixFailed_ShouldOfferTheFindingsAgain()
  {
    var entry = Entry(fixRuns: [new Run { Id = 9, Status = RunStatus.Failed }], findings: [Finding("a.cs", 1, FindingStatus.Accepted, fixRun: 9)]);

    Assert.Null(entry.FixRefusal);
    Assert.Single(entry.LeftToFix);
  }

  private static BoardEntry Entry(bool offered = true, bool noRun = false, IReadOnlyList<Run>? fixRuns = null, IReadOnlyList<ReviewFinding>? findings = null) => new(
    new PullRequest(4, "ACME-101", "", "factory/ACME-101-1", "main", PullRequestState.Open, "factory", DateTimeOffset.UnixEpoch),
    null,
    findings ?? [Finding("a.cs", 1, FindingStatus.Accepted)],
    noRun ? null : new Run { Id = 1 },
    fixRuns,
    offered);

  private static ReviewFinding Finding(string path, int line, FindingStatus status, int? fixRun = null) => new()
  {
    FilePath = path,
    Line = line,
    Status = status,
    Severity = FindingSeverity.Major,
    Category = "missing tests",
    Reason = "No test covers it.",
    FixRunId = fixRun,
  };
}
