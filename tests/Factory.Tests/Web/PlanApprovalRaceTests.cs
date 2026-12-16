using Factory.Core.Domain;
using Factory.Core.Ports;
using Factory.Persistence;
using Factory.Tests.Support;
using Factory.Web.Hosting;
using Microsoft.EntityFrameworkCore;

namespace Factory.Tests.Web;

/// <summary>
/// REQ-034 AC18 (ADR-p72h): withdrawing a plan's approval and the night runner's start of its waiting run decide in one
/// write, in either order. The source control's hooks put the other side at the exact point in between; no sleeps.
/// </summary>
public sealed class PlanApprovalRaceTests : IDisposable
{
  private readonly FactoryConfigCopy _config = new();
  private readonly DemoHarness _demo;
  private HookedSourceControl? _sourceControl;

  public PlanApprovalRaceTests()
  {
    // Runs that share files wait, so the runner lists the open pull requests between reading and starting a run.
    _config.Replace("budgets.yaml", "waitForSharedFiles: false", "waitForSharedFiles: true");
    _demo = new DemoHarness(new DemoApp
    {
      ConfigDirectory = _config.Directory,
      ExtraServices = s => HookedSourceControl.Wrap(s, hooked => _sourceControl = hooked),
    });
  }

  public void Dispose()
  {
    _demo.Dispose();
    _config.Dispose();
  }

  private PlanningService Planning => _demo.Service<PlanningService>();

  private HookedSourceControl SourceControl => _sourceControl ??= (HookedSourceControl)_demo.Service<ISourceControl>();

  [Fact]
  public async Task TickAsync_WhenTheApprovalIsWithdrawnAfterTheRunnerReadTheRun_ShouldNotStartIt()
  {
    var plan = await ApprovedAndDueAsync();
    var withdrawn = false;
    SourceControl.BeforeListPullRequests = async () =>
    {
      await Planning.UnapproveAsync(plan.Id, DemoHarness.User);
      withdrawn = true;
    };

    var started = await _demo.Service<NightRunner>().TickAsync();

    Assert.True(withdrawn);
    Assert.Empty(started);
    var run = (await Planning.LatestRunOfAsync(plan.Id))!;
    Assert.Equal((RunStatus.Cancelled, (DateTimeOffset?)null), (run.Status, run.StartedAt));
    Assert.Equal(PlanState.Drafted, (await Planning.FindAsync("ACME-101"))!.Plan!.State);
  }

  [Fact]
  public async Task UnapproveAsync_WhenTheRunnerStartedTheRunFirst_ShouldRefuseAndKeepTheRunGoing()
  {
    var plan = await ApprovedAndDueAsync();
    PlanRefusedException? refused = null;
    SourceControl.BeforeCreatePullRequest = async () =>
      refused = await Assert.ThrowsAsync<PlanRefusedException>(() => Planning.UnapproveAsync(plan.Id, DemoHarness.User));

    var started = await _demo.Service<NightRunner>().TickAsync();

    Assert.NotNull(refused);
    Assert.Contains("is running", refused.Message);
    var run = (await Planning.LatestRunOfAsync(plan.Id))!;
    Assert.Equal([run.Id], started);
    Assert.Equal(RunStatus.Succeeded, run.Status);
    Assert.Equal(PlanState.Approved, (await Planning.FindAsync("ACME-101"))!.Plan!.State);
  }

  // An approved plan whose run waits to start and is due now.
  private async Task<ImplementationPlan> ApprovedAndDueAsync()
  {
    await _demo.ApproveSpecAsync("ACME-101");
    var plan = await Planning.WriteAsync("ACME-101", DemoHarness.User);
    var started = await _demo.Service<PlanApprovalService>().ApproveAndStartAsync(plan.Id, DemoHarness.User);
    Assert.Empty(started.Start.Problems);
    await using var db = await _demo.Service<IDbContextFactory<FactoryDbContext>>().CreateDbContextAsync();
    var run = await db.Runs.AsNoTracking().SingleAsync(r => r.PlanId == plan.Id);
    Assert.Equal(RunStatus.Planned, run.Status);
    if (run.NotBefore is { } notBefore)
    {
      _demo.App.Time.Set(notBefore.AddMinutes(1));
    }

    return started.Plan;
  }
}
