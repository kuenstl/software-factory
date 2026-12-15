using Factory.Core.Execution;
using Factory.Executors.Fake;
using Factory.Tests.Support;

namespace Factory.Tests.Executors;

public class FakeExecutorTests
{
  private static readonly WorkspaceInfo Workspace = new("unused", "main", "base");
  private readonly FakeExecutor _executor = new();

  [Fact]
  public async Task ExecuteAsync_WhenTheTicketHasACannedReport_ShouldSucceedWithItsFindingsAndNoPatch()
  {
    var bundle = TestBundles.For("ACME-106");

    var result = await _executor.ExecuteAsync(bundle, Workspace, CancellationToken.None);

    Assert.Equal((ExecutionStatus.Succeeded, ""), (result.Status, result.Patch));
    Assert.Equal(5, result.Report.OpenQuestions.Count);
    Assert.All(result.Report.OpenQuestions, f => Assert.StartsWith("src/Acme.Thermostat/", f));
  }

  [Fact]
  public async Task ExecuteAsync_WhenTheRunTypeHasItsOwnCannedReport_ShouldSucceedWithIt()
  {
    var bundle = TestBundles.For("ACME-103");
    bundle = bundle with { Manifest = bundle.Manifest with { RunType = "triage" } };

    var result = await _executor.ExecuteAsync(bundle, Workspace, CancellationToken.None);

    Assert.Equal((ExecutionStatus.Succeeded, ""), (result.Status, result.Patch));
    Assert.StartsWith("kind: feature", result.Report.OpenQuestions[0]);
  }

  [Fact]
  public async Task ExecuteAsync_WhenTheRunTypeMayNotWrite_ShouldNotReturnTheTicketsCannedPatch()
  {
    var bundle = TestBundles.For("ACME-101");
    bundle = bundle with { Manifest = bundle.Manifest with { RunType = "triage", DeniedTools = ["write", "url"] } };

    var result = await _executor.ExecuteAsync(bundle, Workspace, CancellationToken.None);

    Assert.Equal((ExecutionStatus.Blocked, ""), (result.Status, result.Patch));
  }

  [Fact]
  public async Task ExecuteAsync_WhenTheBundleIsACriticRound_ShouldReturnTheStartPatchUnchangedWithAQuestion()
  {
    // REQ-mj26 AC11: the canned demo agent has no fix for the critics' findings.
    var bundle = TestBundles.For("ACME-101");
    bundle = bundle with { Manifest = bundle.Manifest with { CriticRound = 1 } };
    var start = FakeExecutor.LoadPatch("ACME-101", "v1")!;

    var result = await _executor.ExecuteAsync(bundle, Workspace with { StartPatch = start }, CancellationToken.None);

    Assert.Equal((ExecutionStatus.Succeeded, start), (result.Status, result.Patch));
    Assert.Equal([FakeExecutor.LeftUnchangedQuestion], result.Report.OpenQuestions);
  }

  [Fact]
  public async Task ExecuteAsync_WhenRun_ShouldReportItsTrajectoryLineByLineAndTheTokensSoFar()
  {
    var progress = new RecordingProgress();

    var result = await _executor.ExecuteAsync(TestBundles.For("ACME-101"), Workspace, progress, CancellationToken.None);

    Assert.Equal([FakeExecutor.WorkingPhase], progress.Phases);
    Assert.Equal(result.Trajectory, progress.Lines);
    Assert.Equal(result.TokenUsage.Sum(t => t.Tokens), progress.TokenTotals[^1]);
  }

  [Fact]
  public void LoadReport_WhenTheRunTypeHasNoReportOfItsOwn_ShouldFallBackToTheTicketsReport()
  {
    Assert.Equal(FakeExecutor.LoadReport("ACME-106"), FakeExecutor.LoadReport("ACME-106", "tech-debt-scan"));
    Assert.Null(FakeExecutor.LoadReport("ACME-103"));
  }

  [Fact]
  public void CannedTickets_WhenLoaded_ShouldListTheDemoTicketsWithPatches()
  {
    Assert.Equal(["ACME-101", "ACME-102", "ACME-105", "ACME-107"], FakeExecutor.CannedTickets);
  }

  [Fact]
  public async Task ExecuteAsync_WhenTicketHasACannedPatch_ShouldSucceedWithThatPatch()
  {
    var result = await _executor.ExecuteAsync(TestBundles.For("ACME-101"), Workspace, CancellationToken.None);

    Assert.Equal((ExecutionStatus.Succeeded, FakeExecutor.LoadPatch("ACME-101", "v1")), (result.Status, result.Patch));
  }

  [Fact]
  public async Task ExecuteAsync_WhenTicketHasNoCannedPatch_ShouldBlockWithAnOpenQuestion()
  {
    var result = await _executor.ExecuteAsync(TestBundles.For("ACME-103"), Workspace, CancellationToken.None);

    Assert.Equal((ExecutionStatus.Blocked, "", 1), (result.Status, result.Patch, result.Report.OpenQuestions.Count));
  }

  [Fact]
  public async Task ExecuteAsync_WhenRun_ShouldReportTokensPerContextSource()
  {
    var result = await _executor.ExecuteAsync(TestBundles.For("ACME-101"), Workspace, CancellationToken.None);

    Assert.Equal(["prompt", "spec", "repository", "tool-output"], result.TokenUsage.Select(t => t.Source));
  }

  [Fact]
  public async Task ExecuteAsync_WhenCancelled_ShouldThrow()
  {
    await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
      _executor.ExecuteAsync(TestBundles.For("ACME-101"), Workspace, new CancellationToken(canceled: true)));
  }

  [Fact]
  public void LoadPatch_WhenThePromptVersionHasItsOwnPatch_ShouldPreferIt()
  {
    Assert.Contains("NightEnd = new(5, 0)", FakeExecutor.LoadPatch("ACME-101", "v1"));
  }

  [Fact]
  public void LoadPatch_WhenThePromptVersionHasNoPatch_ShouldFallBackToTheTicketsPatch()
  {
    Assert.Equal(FakeExecutor.LoadPatch("ACME-101"), FakeExecutor.LoadPatch("ACME-101", "v2"));
  }

  [Theory]
  [InlineData("ACME-101")]
  [InlineData("ACME-102")]
  [InlineData("ACME-101.v1")]
  [InlineData("ACME-102.v2")]
  [InlineData("ACME-107")]
  public async Task LoadPatch_WhenAppliedToTheDemoRepository_ShouldApplyCleanly(string ticketKey)
  {
    using var temp = new TempDirectory();
    Git.CopyDemoRepo(temp.Path);
    var patchFile = Path.Combine(temp.Path, "change.diff");
    var parts = ticketKey.Split('.');
    await File.WriteAllTextAsync(patchFile, FakeExecutor.LoadPatch(parts[0], parts.Length > 1 ? parts[1] : null));

    var (exitCode, output) = await Git.RunAsync(temp.Path, "apply", "--check", patchFile);

    Assert.True(exitCode == 0, output);
  }

  [Fact]
  public async Task ExecuteAsync_WhenTheTicketHasCannedNotes_ShouldGiveTheAgentsReasonPerFile()
  {
    var result = await _executor.ExecuteAsync(TestBundles.For("ACME-101"), Workspace, CancellationToken.None);

    Assert.Equal(["src/Acme.Thermostat/Thermostat.cs", "tests/Acme.Thermostat.Tests/ThermostatTests.cs"], result.Report.ChangeNotes.Select(n => n.Path));
    Assert.StartsWith("Night mode", result.Report.ChangeNotes[0].Why);
  }

  [Fact]
  public async Task ExecuteAsync_WhenTheTicketHasNoCannedNotes_ShouldGiveAPlainReasonPerChangedFile()
  {
    var result = await _executor.ExecuteAsync(TestBundles.For("ACME-107"), Workspace, CancellationToken.None);

    Assert.Equal(2, result.Report.ChangeNotes.Count);
    Assert.Contains(result.Report.ChangeNotes, n => n.Path.StartsWith("tests/", StringComparison.Ordinal) && n.Why.StartsWith("Tests for", StringComparison.Ordinal));
  }

  [Fact]
  public async Task ExecuteAsync_WhenAReviewFixHasACannedPatch_ShouldSucceedWithItAndItsNotes()
  {
    var bundle = TestBundles.For("ACME-101");
    bundle = bundle with { Manifest = bundle.Manifest with { RunType = "fix-review", FixesPullRequest = 1 } };

    var result = await _executor.ExecuteAsync(bundle, Workspace, CancellationToken.None);

    Assert.Equal((ExecutionStatus.Succeeded, FakeExecutor.LoadPatch("ACME-101", "fix-review")), (result.Status, result.Patch));
    Assert.Contains("pull request #1", result.Report.Summary);
    Assert.StartsWith("Addressed the accepted spec deviation", result.Report.ChangeNotes[0].Why);
  }

  [Fact]
  public async Task ExecuteAsync_WhenAReviewFixHasNoCannedPatch_ShouldBlockInsteadOfReturningTheTicketsPatch()
  {
    var bundle = TestBundles.For("ACME-102");
    bundle = bundle with { Manifest = bundle.Manifest with { RunType = "fix-review", FixesPullRequest = 2 } };

    var result = await _executor.ExecuteAsync(bundle, Workspace, CancellationToken.None);

    Assert.Equal((ExecutionStatus.Blocked, ""), (result.Status, result.Patch));
  }

  [Fact]
  public async Task LoadPatch_WhenTheReviewFixIsAppliedOnTopOfTheV1PullRequest_ShouldApplyCleanly()
  {
    using var temp = new TempDirectory();
    Git.CopyDemoRepo(temp.Path);
    var patchFile = Path.Combine(temp.Path, "change.diff");
    await File.WriteAllTextAsync(patchFile, FakeExecutor.LoadPatch("ACME-101", "v1"));
    var (applied, applyOutput) = await Git.RunAsync(temp.Path, "apply", patchFile);
    Assert.True(applied == 0, applyOutput);
    await File.WriteAllTextAsync(patchFile, FakeExecutor.LoadPatch("ACME-101", "fix-review"));

    var (exitCode, output) = await Git.RunAsync(temp.Path, "apply", "--check", patchFile);

    Assert.True(exitCode == 0, output);
  }
}
