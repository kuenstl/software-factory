using Factory.Core.Bundles;
using Factory.Core.Execution;
using Factory.Executors.Fake;
using Factory.Tests.Support;

namespace Factory.Tests.Executors;

public class FakeExecutorTests
{
  private static readonly WorkspaceInfo Workspace = new("unused", "main", "base");
  private readonly FakeExecutor _executor = new();

  [Fact]
  public void CannedTickets_WhenLoaded_ShouldListTheDemoTicketsWithPatches()
  {
    Assert.Equal(["ACME-101", "ACME-102"], FakeExecutor.CannedTickets);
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
  public async Task ExecuteAsync_WhenGivenATaskBundle_ShouldReturnThatTasksCannedPatch()
  {
    var bundle = TestBundles.For("ACME-101");
    bundle = bundle with { Manifest = bundle.Manifest with { Step = new TaskStep(1, 1) } };

    var result = await new FakeExecutor().ExecuteAsync(bundle, new WorkspaceInfo("unused", "main", "base"), CancellationToken.None);

    Assert.Equal((ExecutionStatus.Succeeded, FakeExecutor.LoadTaskPatch("ACME-101", "v1", new TaskStep(1, 1))), (result.Status, result.Patch));
    Assert.Contains("+    private static readonly TimeOnly NightEnd = new(6, 0);", result.Patch);
  }

  [Theory]
  [InlineData(1, 0, true)]
  [InlineData(2, 0, false)]
  [InlineData(1, 1, false)]
  public void LoadTaskPatch_WhenTheTicketHasNoTaskPatches_ShouldGiveTheWholePatchToTheFirstSessionOnly(int task, int round, bool whole) =>
    Assert.Equal(whole ? FakeExecutor.LoadPatch("ACME-102", "v1") : "", FakeExecutor.LoadTaskPatch("ACME-102", "v1", new TaskStep(task, round)));

  [Fact]
  public void LoadTaskPatch_WhenTheTicketHasNoCannedPatch_ShouldBeNull() =>
    Assert.Null(FakeExecutor.LoadTaskPatch("ACME-103", "v1", new TaskStep(1, 0)));
}
