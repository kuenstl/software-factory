using Factory.Connectors.Fakes;
using Factory.Core;
using Factory.Core.Domain;
using Factory.Core.Ports;
using Factory.Core.Refinement;

namespace Factory.Tests.Refinements;

/// <summary>REQ-qj87 AC9, AC10: what a run's pull request adds and what its patch must not touch.</summary>
public class AcceptanceSuitesTests
{
  private static Refinement Draft(bool withSteps)
  {
    var refinement = new Refinement
    {
      VisibleScenarios = [new() { FileName = "acme-101-night.feature", Content = "Feature: Night\n" }],
      HiddenScenarios = [new() { FileName = "acme-101-night.feature", Content = "Feature: Night hidden\n" }],
    };
    if (withSteps)
    {
      refinement.AcceptanceSteps = new AcceptanceSteps
      {
        ScenariosHash = ScenarioChecks.Hash(refinement.HiddenScenarios),
        Project = "tests/Acceptance",
        Steps = "tests/Acceptance/Steps",
        ProjectGenerated = true,
        Files = [new() { Path = "tests/Acceptance/Acceptance.csproj", Content = "<Project />" }, new() { Path = "tests/Acceptance/Steps/Generated/ACME101Steps.cs", Content = "class A {}" }],
      };
    }

    return refinement;
  }

  [Fact]
  public void PullRequestFiles_WhenStepsAreStored_ShouldAddBothFeaturesAndTheStepsInTheirProject()
  {
    var files = AcceptanceSuites.PullRequestFiles(Draft(withSteps: true), new ScenarioOptions(), "ACME-101")!;

    Assert.Equal("Acceptance scenarios for ACME-101", files.Message);
    Assert.Equal(
      ["tests/Acceptance/Features/ACME-101/acme-101-night.feature", "tests/Acceptance/Features/ACME-101/Hidden/acme-101-night-hidden.feature", "tests/Acceptance/Acceptance.csproj", "tests/Acceptance/Steps/Generated/ACME101Steps.cs"],
      files.Files.Select(f => f.Path));
    Assert.Equal("The commit \"Acceptance scenarios for ACME-101\" adds 1 visible and 1 hidden feature files and `tests/Acceptance/Acceptance.csproj`, `tests/Acceptance/Steps/Generated/ACME101Steps.cs`; the hidden ones graded this run (REQ-qj87).", AcceptanceSuites.Describe(files));
  }

  [Fact]
  public void PullRequestFiles_WhenNoStepsAreStored_ShouldPutTheFeaturesInTheConfiguredProject()
  {
    var files = AcceptanceSuites.PullRequestFiles(Draft(withSteps: false), new ScenarioOptions(), "ACME-101")!;

    Assert.All(files.Files, f => Assert.StartsWith("tests/Acme.Thermostat.Tests/Features/ACME-101/", f.Path, StringComparison.Ordinal));
  }

  [Fact]
  public void PullRequestFiles_WhenTheRefinementHasNoScenarios_ShouldBeNull() =>
    Assert.Null(AcceptanceSuites.PullRequestFiles(new Refinement(), new ScenarioOptions(), "ACME-101"));

  [Fact]
  public void GuardedPaths_WhenTheProjectWasGenerated_ShouldGuardItsFolderTheStepsAndTheFeatures() =>
    Assert.Equal(
      ["tests/Acceptance/Features/ACME-101/", "tests/Acceptance/Acceptance.csproj", "tests/Acceptance/Steps/Generated/ACME101Steps.cs", "tests/Acceptance/"],
      AcceptanceSuites.GuardedPaths(Draft(withSteps: true), new ScenarioOptions(), "ACME-101"));

  [Fact]
  public void AsNewFilesPatch_WhenFilesAreGiven_ShouldBeOneNewFileDiffEach()
  {
    var patch = new FilesCommit("m", [new() { Path = "a/b.feature", Content = "one\ntwo\n" }]).AsNewFilesPatch();

    Assert.Equal("diff --git a/a/b.feature b/a/b.feature\nnew file mode 100644\n--- /dev/null\n+++ b/a/b.feature\n@@ -0,0 +1,2 @@\n+one\n+two\n", patch);
  }

  [Theory]
  [InlineData("/etc/passwd")]
  [InlineData("../x")]
  [InlineData("src/.git/config")]
  public void PathIn_WhenThePathLeavesTheRepository_ShouldRefuse(string path) =>
    Assert.Throws<InvalidOperationException>(() => FilesCommit.PathIn(Path.GetTempPath(), path));

  [Fact]
  public async Task PushBranchAsync_WhenFilesAreGiven_ShouldKeepThemAndShowThemInThePullRequestDiff()
  {
    var repo = new RepositoryRef("ACME", "thermostat");
    var bitbucket = new InMemoryBitbucket(TimeProvider.System, repo);
    var files = AcceptanceSuites.PullRequestFiles(Draft(withSteps: true), new ScenarioOptions(), "ACME-101");

    await bitbucket.PushBranchAsync(repo, "factory/ACME-101-1", "main", "", "m", files: files);
    var pullRequest = await bitbucket.CreatePullRequestAsync(repo, new NewPullRequest("t", "d", "factory/ACME-101-1", "main"));

    Assert.Same(files, bitbucket.FilesOf("factory/ACME-101-1"));
    Assert.Contains("+++ b/tests/Acceptance/Features/ACME-101/Hidden/acme-101-night-hidden.feature", await bitbucket.GetPullRequestDiffAsync(repo, pullRequest.Id), StringComparison.Ordinal);
  }
}
