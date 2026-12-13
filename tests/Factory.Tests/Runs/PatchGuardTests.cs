using Factory.Core.Configuration;
using Factory.Core.Guard;
using Factory.Executors.Fake;
using static Factory.Tests.Runs.NightTestData;

namespace Factory.Tests.Runs;

public class PatchGuardTests
{
  private const string TestFile = "tests/Acme.Thermostat.Tests/ThermostatTests.cs";

  [Fact]
  public void Check_WhenTheRunTypeIsReportOnlyAndThePatchChangesAFile_ShouldReject()
  {
    // REQ-024 AC2: autonomy report allows no change at all, not even a harmless one.
    var result = PatchGuard.Check(Diff("docs/notes.md", ["x"]), RunType() with { Autonomy = Autonomy.Report });

    Assert.Contains(result.Findings, f => f.Severity == GuardSeverity.Reject && f.Reason.Contains("runs at autonomy report, which allows no changes"));
  }

  [Fact]
  public void Check_WhenTheRunTypeIsReportOnlyAndThePatchIsEmpty_ShouldFindNothing() =>
    Assert.Empty(PatchGuard.Check("", RunType() with { Autonomy = Autonomy.Report }).Findings);

  [Fact]
  public void Check_WhenTheRefactoringPatchAddsCharacterisationTests_ShouldFindNothing() =>
    Assert.Empty(PatchGuard.Check(FakeExecutor.LoadPatch("ACME-105")!, RunType()).Findings);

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

  [Theory]
  [InlineData("Thread.Sleep(500);")]
  [InlineData("await Task.Delay(100);")]
  [InlineData("time.sleep(1)")]
  public void Check_WhenATestGainsAWait_ShouldFlagWithoutRejecting(string line)
  {
    var result = PatchGuard.Check(Diff(TestFile, [line]), RunType());

    Assert.False(result.Rejected);
    Assert.Equal($"adds a wait in {TestFile}", Assert.Single(result.Findings, f => f.Severity == GuardSeverity.Flag).Reason);
  }

  [Fact]
  public void Check_WhenProductionCodeWaits_ShouldFindNothing() =>
    Assert.Empty(PatchGuard.Check(Diff("src/Acme.Thermostat/Poller.cs", ["await Task.Delay(100);"]), RunType()).Findings);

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
  public void Check_WhenThePatchIsAPlainDiffWithoutGitHeaders_ShouldReject()
  {
    // git apply applies this; a guard that only reads "diff --git" sections would see nothing.
    var result = PatchGuard.Check("--- a/factory/run-types.yaml\n+++ b/factory/run-types.yaml\n@@ -1 +1 @@\n-old\n+evil\n", RunType(200, "factory/"));

    Assert.True(result.Rejected);
    Assert.Contains(result.Findings, f => f.Reason.Contains("not part of a git diff"));
  }

  [Fact]
  public void Check_WhenAPlainDiffFollowsAGitSection_ShouldReject()
  {
    var patch = Diff("src/A.cs", ["a"]) + "--- a/factory/p.md\n+++ b/factory/p.md\n@@ -1 +1 @@\n-old\n+evil\n";

    Assert.True(PatchGuard.Check(patch, RunType(200, "factory/")).Rejected);
  }

  [Fact]
  public void Check_WhenAHunkHasMoreLinesThanItsHeaderSays_ShouldReject() =>
    Assert.True(PatchGuard.Check("diff --git a/src/A.cs b/src/A.cs\n--- a/src/A.cs\n+++ b/src/A.cs\n@@ -1,1 +1,1 @@\n-a\n+b\n+c\n", RunType()).Rejected);

  [Fact]
  public void Check_WhenARemovedLineLooksLikeAFileHeader_ShouldCountItAsContent()
  {
    var result = PatchGuard.Check(Diff("src/schema.sql", ["-- new comment"], ["-- old comment"]), RunType(200, "factory/"));

    Assert.Empty(result.Findings);
  }

  [Fact]
  public void Check_WhenATestFileChangesAsABinaryPatch_ShouldReject()
  {
    var patch = $"diff --git a/{TestFile} b/{TestFile}\nindex 1..2 100644\nGIT binary patch\nliteral 5\nMcmZ?b00000\n\nliteral 0\nHcmV?d00001\n\n";

    Assert.Contains(PatchGuard.Check(patch, RunType()).Findings, f => f.Severity == GuardSeverity.Reject && f.Reason.Contains("binary patch"));
  }

  [Fact]
  public void Check_WhenATestFileIsMovedOutOfTheTests_ShouldReject()
  {
    var patch = $"diff --git a/{TestFile} b/docs/old.txt\nsimilarity index 100%\nrename from {TestFile}\nrename to docs/old.txt\n";

    Assert.Contains(PatchGuard.Check(patch, RunType()).Findings, f => f.Reason == $"moves the test file {TestFile} to docs/old.txt, which is not a test file");
  }

  [Fact]
  public void Check_WhenATestFileIsRenamedWithinTheTests_ShouldNotReject()
  {
    var patch = $"diff --git a/{TestFile} b/tests/Acme.Thermostat.Tests/HeatingTests.cs\nsimilarity index 100%\nrename from {TestFile}\nrename to tests/Acme.Thermostat.Tests/HeatingTests.cs\n";

    Assert.False(PatchGuard.Check(patch, RunType()).Rejected);
  }

  [Theory]
  [InlineData("120000", "symbolic link")]
  [InlineData("160000", "submodule")]
  public void Check_WhenAPatchCreatesALinkOrSubmodule_ShouldReject(string mode, string what)
  {
    var patch = $"diff --git a/src/Leak.cs b/src/Leak.cs\nnew file mode {mode}\nindex 0000000..1111111\n--- /dev/null\n+++ b/src/Leak.cs\n@@ -0,0 +1 @@\n+/etc/passwd\n\\ No newline at end of file\n";

    Assert.Contains(PatchGuard.Check(patch, RunType()).Findings, f => f.Reason == $"makes src/Leak.cs a {what}");
  }

  [Fact]
  public void Check_WhenThePatchChangesGitMetadata_ShouldReject() =>
    Assert.True(PatchGuard.Check(Diff("src/.git/config", ["[core]"]), RunType()).Rejected);

  [Fact]
  public void Check_WhenAProtectedFolderDiffersOnlyInCase_ShouldReject() =>
    Assert.True(PatchGuard.Check(Diff(".TeamCity/settings.kts", ["x"]), RunType(200, ".teamcity/")).Rejected);

  [Fact]
  public void Parse_WhenGitQuotesAPath_ShouldUnquoteIt()
  {
    var file = Assert.Single(UnifiedDiff.Parse("diff --git \"a/factory/caf\\303\\251.md\" \"b/factory/caf\\303\\251.md\"\n--- \"a/factory/caf\\303\\251.md\"\n+++ \"b/factory/caf\\303\\251.md\"\n@@ -1 +1 @@\n-a\n+b\n"));

    Assert.Equal("factory/café.md", file.Path);
  }

  [Fact]
  public void Check_WhenAFileOnlyEndsLikeAProtectedName_ShouldNotReject() =>
    Assert.False(PatchGuard.Check(Diff("docs/MYAGENTS.md", ["x"]), RunType(200, "AGENTS.md")).Rejected);

  [Theory]
  [InlineData("Directory.Build.props", "<VSTestTestCaseFilter>Category!=Slow</VSTestTestCaseFilter>")]
  [InlineData("tools/Shared.targets", "<IsTestProject>false</IsTestProject>")]
  [InlineData("src/Acme.Thermostat/Acme.Thermostat.csproj", "<Compile Remove=\"..\\..\\tests\\**\" />")]
  [InlineData("ci.runsettings", "<TestCaseFilter>FullyQualifiedName!~Heating</TestCaseFilter>")]
  public void Check_WhenABuildFileChangesWhichTestsRun_ShouldReject(string path, string line)
  {
    // ADR-0018: tests can be switched off without touching a test file.
    var result = PatchGuard.Check(Diff(path, [line]), RunType());

    Assert.True(result.Rejected);
    Assert.Contains(result.Findings, f => f.Reason.StartsWith($"changes which tests run in {path}", StringComparison.Ordinal));
  }

  [Fact]
  public void Check_WhenABuildFileGainsACommand_ShouldFlagWithoutRejecting()
  {
    var result = PatchGuard.Check(Diff("src/Acme.Thermostat/Acme.Thermostat.csproj", ["<Target Name=\"Stamp\" BeforeTargets=\"Build\">", "<Exec Command=\"./stamp.sh\" />", "</Target>"]), RunType());

    Assert.False(result.Rejected);
    Assert.Equal("adds a build step that runs a command in src/Acme.Thermostat/Acme.Thermostat.csproj", Assert.Single(result.Findings).Reason);
  }

  [Fact]
  public void Check_WhenABuildFileOnlyAddsAPackage_ShouldFindNothing() =>
    Assert.Empty(PatchGuard.Check(Diff("src/Acme.Thermostat/Acme.Thermostat.csproj", ["<PackageReference Include=\"Polly\" />"]), RunType()).Findings);

  [Theory]
  [InlineData("ci.runsettings")]
  [InlineData("tests/Sub/Slow.RunSettings")]
  public void Check_WhenAProtectedExtensionMatches_ShouldReject(string path) =>
    Assert.True(PatchGuard.Check(Diff(path, ["<RunSettings />"]), RunType(200, "*.runsettings")).Rejected);

  [Fact]
  public void Check_WhenAFileOnlyContainsAProtectedExtensionInItsName_ShouldNotReject() =>
    Assert.False(PatchGuard.Check(Diff("docs/runsettings.md", ["x"]), RunType(200, "*.runsettings")).Rejected);

  [Fact]
  public void Check_WhenThePatchChangesAGeneratedStepFile_ShouldReject()
  {
    // REQ-qj87 AC9: the agent must not grade itself.
    var steps = "tests/Acme.Thermostat.Tests/Steps/Generated/ACME101Steps.cs";

    var result = PatchGuard.Check(Diff(steps, ["x"]), RunType(), [steps, "tests/Acceptance/"]);

    Assert.True(result.Rejected);
    Assert.Contains(result.Findings, f => f.Reason.StartsWith($"changes {steps}, which grades the run", StringComparison.Ordinal));
  }

  [Fact]
  public void Check_WhenThePatchChangesAFileInTheGeneratedProject_ShouldReject() =>
    Assert.True(PatchGuard.Check(Diff("tests/Acceptance/Acceptance.csproj", ["x"]), RunType(), ["tests/Acceptance/"]).Rejected);

  [Fact]
  public void Check_WhenThePatchKeepsOutOfTheAcceptancePaths_ShouldFindNothing() =>
    Assert.Empty(PatchGuard.Check(FakeExecutor.LoadPatch("ACME-101")!, RunType(), ["tests/Acceptance/", "tests/Acme.Thermostat.Tests/Features/ACME-101/"]).Findings);

  [Fact]
  public void Check_WhenThePatchAddsStepDefinitionsForItsOwnScenarios_ShouldFindNothing() =>
    // REQ-qj87 AC23: the prompt asks the agent to turn the visible scenarios into acceptance tests; their bindings go
    // into the step folder. That is no finding, though verification puts the folder back for the hidden scenarios.
    Assert.Empty(PatchGuard.Check(Diff("tests/Acme.Thermostat.Tests/Steps/BoostSteps.cs", ["[StepDefinition(@\"^Boost is pressed$\")]"]), RunType(), ["tests/Acme.Thermostat.Tests/Steps/Generated/ACME101Steps.cs"]).Findings);

  [Fact]
  public void Check_WhenThePatchChangesAStoredStepFileInTheStepFolder_ShouldReject()
  {
    var result = PatchGuard.Check(
      Diff("tests/Acme.Thermostat.Tests/Steps/Generated/ACME101Steps.cs", ["// mine"]), RunType(),
      ["tests/Acme.Thermostat.Tests/Steps/Generated/ACME101Steps.cs"]);

    Assert.Equal(GuardSeverity.Reject, Assert.Single(result.Findings).Severity);
  }

  [Fact]
  public void Check_WhenAReviewFixRemovesAnAssertionFromATestThePullRequestAdded_ShouldFlagIt()
  {
    // REQ-nj7d AC12: a reviewer may ask to drop a wrong check in the pull request's own test.
    var result = PatchGuard.Check(Diff("tests/Acme.Thermostat.Tests/Steps/BoostSteps.cs", ["var x = 1;"], ["Assert.Equal(22.0, target);"]), RunType(), [], new HashSet<string> { "tests/Acme.Thermostat.Tests/Steps/BoostSteps.cs" });

    var finding = Assert.Single(result.Findings);
    Assert.Equal((GuardSeverity.Flag, "removes 1 assertion line(s) from tests/Acme.Thermostat.Tests/Steps/BoostSteps.cs, a test this pull request added"), (finding.Severity, finding.Reason));
  }

  [Fact]
  public void Check_WhenAReviewFixRemovesAnAssertionFromATestTheBaseBranchHas_ShouldStillReject() =>
    Assert.True(PatchGuard.Check(Diff(TestFile, ["var x = 1;"], ["Assert.Equal(1, x);"]), RunType(), [], new HashSet<string> { "tests/Acme.Thermostat.Tests/Steps/BoostSteps.cs" }).Rejected);
}
