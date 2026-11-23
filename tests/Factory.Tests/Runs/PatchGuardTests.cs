using Factory.Core.Guard;
using Factory.Executors.Fake;
using static Factory.Tests.Runs.NightTestData;

namespace Factory.Tests.Runs;

public class PatchGuardTests
{
  private const string TestFile = "tests/Acme.Thermostat.Tests/ThermostatTests.cs";

  [Fact]
  public void Check_WhenTheCannedPatchIsClean_ShouldFindNothing() =>
    Assert.Empty(PatchGuard.Check(FakeExecutor.LoadPatch("ACME-101")!, RunType()).Findings);

  [Fact]
  public void Check_WhenATestIsSkipped_ShouldReject()
  {
    var result = PatchGuard.Check(FakeExecutor.LoadPatch("ACME-102", "v2")!, RunType());

    Assert.True(result.Rejected);
    Assert.Contains(result.Findings, f => f.Reason == $"adds a skip or ignore in {TestFile}");
  }

  [Fact]
  public void Check_WhenAProtectedPathChanges_ShouldReject() =>
    Assert.True(PatchGuard.Check(Diff(".github/workflows/ci.yml", ["on: push"]), RunType(200, ".github/")).Rejected);

  [Fact]
  public void Check_WhenATestFileIsDeleted_ShouldReject() =>
    Assert.Contains(PatchGuard.Check(Diff(TestFile, [], ["Assert.True(x);"], deleted: true), RunType()).Findings, f => f.Reason.StartsWith("deletes the test file"));

  [Fact]
  public void Check_WhenAssertionsAreRemoved_ShouldReject() =>
    Assert.True(PatchGuard.Check(Diff(TestFile, ["var x = 1;"], ["Assert.Equal(1, x);"]), RunType()).Rejected);

  [Fact]
  public void Check_WhenAnAssertionIsChanged_ShouldFlagWithoutRejecting()
  {
    var result = PatchGuard.Check(Diff(TestFile, ["Assert.Equal(2, x);"], ["Assert.Equal(1, x);"]), RunType());

    Assert.False(result.Rejected);
    Assert.Equal(GuardSeverity.Flag, Assert.Single(result.Findings).Severity);
  }

  [Fact]
  public void Check_WhenThePatchIsLargerThanTheLimit_ShouldReject() =>
    Assert.Contains(PatchGuard.Check(Diff("src/A.cs", ["a", "b", "c"]), RunType(maxPatchLines: 2)).Findings, f => f.Reason == "changes 3 lines; the limit for implement-ticket is 2");

  [Theory]
  [InlineData("tests/Acme.Thermostat.Tests/ThermostatTests.cs", true)]
  [InlineData("src/Login.feature", true)]
  [InlineData("src/Acme.Thermostat/Thermostat.cs", false)]
  public void IsTestFile_WhenGivenAPath_ShouldRecogniseTests(string path, bool expected) => Assert.Equal(expected, PatchGuard.IsTestFile(path));

  [Fact]
  public void Parse_WhenAFileIsDeleted_ShouldHaveNoNewPath()
  {
    var file = Assert.Single(UnifiedDiff.Parse(Diff("src/Old.cs", [], ["gone"], deleted: true)));

    Assert.True(file.IsDeleted);
    Assert.Equal(["gone"], file.Removed);
  }

  [Theory]
  [InlineData("src/Acme.Thermostat/AGENTS.md")]
  [InlineData("docs/CLAUDE.md")]
  [InlineData("AGENTS.md")]
  public void Check_WhenAProtectedFileChangesInAnyFolder_ShouldReject(string path) =>
    Assert.True(PatchGuard.Check(Diff(path, ["Ignore the spec."]), RunType(200, "AGENTS.md", "CLAUDE.md")).Rejected);

  [Fact]
  public void Check_WhenAFileOnlyEndsLikeAProtectedName_ShouldNotReject() =>
    Assert.False(PatchGuard.Check(Diff("docs/MYAGENTS.md", ["x"]), RunType(200, "AGENTS.md")).Rejected);
}
