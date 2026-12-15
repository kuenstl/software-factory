using Factory.Connectors.Fakes;
using Factory.Core.Audit;
using Factory.Core.Domain;
using Factory.Core.Ports;
using Factory.Core.Runs;
using Factory.Persistence;
using Factory.Tests.Support;
using Factory.Web.Hosting;
using Microsoft.EntityFrameworkCore;

namespace Factory.Tests.Web;

/// <summary>
/// REQ-034 AC18 (ADR-ky3x): an approved plan's approval can be withdrawn, so it is a draft again, e.g. to answer an
/// open question noticed after approval; refused while its run is running.
/// </summary>
public sealed class PlanUnapproveTests : IDisposable
{
  private readonly DemoHarness _demo = new();

  public void Dispose() => _demo.Dispose();

  private PlanningService Service => _demo.Service<PlanningService>();

  private async Task<ImplementationPlan> ApprovedAndStartedAsync()
  {
    await _demo.ApproveSpecAsync("ACME-101");
    var plan = await Service.WriteAsync("ACME-101", DemoHarness.User);
    var started = await _demo.Service<PlanApprovalService>().ApproveAndStartAsync(plan.Id, DemoHarness.User);
    Assert.Empty(started.Start.Problems);
    return started.Plan;
  }

  private async Task SetRunStatusAsync(int planId, RunStatus status)
  {
    await using var db = await _demo.Service<IDbContextFactory<FactoryDbContext>>().CreateDbContextAsync();
    var run = await db.Runs.SingleAsync(r => r.PlanId == planId);
    run.Status = status;
    await db.SaveChangesAsync();
  }

  [Fact]
  public async Task UnapproveAsync_WhenTheRunHasNotStarted_ShouldMakeThePlanADraftAndCancelTheRun()
  {
    var plan = await ApprovedAndStartedAsync();

    var draft = await Service.UnapproveAsync(plan.Id, DemoHarness.User);

    Assert.Equal((PlanState.Drafted, null, null), (draft.State, draft.ApprovedBy, draft.ApprovedAt));
    var run = (await Service.LatestRunOfAsync(plan.Id))!;
    Assert.Equal(RunStatus.Cancelled, run.Status);
    Assert.NotNull(run.FinishedAt);
    // Cancelled by the person, so its report does not wait on the overview (REQ-016 AC7).
    Assert.False(Attention.ReportUnread(run));
    var audit = await _demo.Service<IAuditLog>().ListAsync(50);
    Assert.Contains(audit, e => e.Action == "plan.unapprove" && e.Target == "ACME-101" && e.Details.Contains($"cancelled run {run.Id}"));
  }

  [Fact]
  public async Task UnapproveAsync_WhenTheRunIsRunning_ShouldRefuseAndKeepTheApproval()
  {
    var plan = await ApprovedAndStartedAsync();
    await SetRunStatusAsync(plan.Id, RunStatus.Running);

    var refused = await Assert.ThrowsAsync<PlanRefusedException>(() => Service.UnapproveAsync(plan.Id, DemoHarness.User));

    Assert.Contains("is running", refused.Message);
    Assert.Equal(PlanState.Approved, (await Service.FindAsync("ACME-101"))!.Plan!.State);
  }

  [Fact]
  public async Task UnapproveAsync_WhenTheRunHasEnded_ShouldLeaveTheRunAsItIs()
  {
    var plan = await ApprovedAndStartedAsync();
    await SetRunStatusAsync(plan.Id, RunStatus.Succeeded);

    await Service.UnapproveAsync(plan.Id, DemoHarness.User);

    Assert.Equal(RunStatus.Succeeded, (await Service.LatestRunOfAsync(plan.Id))!.Status);
  }

  [Fact]
  public async Task UnapproveAsync_WhenThePlanIsADraft_ShouldRefuse()
  {
    await _demo.ApproveSpecAsync("ACME-101");
    var plan = await Service.WriteAsync("ACME-101", DemoHarness.User);

    var refused = await Assert.ThrowsAsync<PlanRefusedException>(() => Service.UnapproveAsync(plan.Id, DemoHarness.User));

    Assert.Equal("The plan is not approved; there is no approval to withdraw.", refused.Message);
  }

  [Fact]
  public async Task UnapproveAsync_WhenThePlanDoesNotExist_ShouldBeNotFound() =>
    await Assert.ThrowsAsync<KeyNotFoundException>(() => Service.UnapproveAsync(999, DemoHarness.User));

  [Fact]
  public async Task AnswerAsync_WhenTheApprovalWasWithdrawn_ShouldTakeANewOpenQuestionAndApproveAgainWithoutWritingSubTasksTwice()
  {
    var plan = await ApprovedAndStartedAsync();
    var subTasks = await SubTasksAsync();
    Assert.Equal(2, subTasks);
    await Service.UnapproveAsync(plan.Id, DemoHarness.User);

    var edited = await Service.UpdateAsync(plan.Id, new PlanEdit(plan.Tasks, plan.Risks, plan.Rollback, plan.OutOfScope, ["Does 06:00 still count as night?"]), DemoHarness.User);
    var answered = await Service.AnswerAsync(edited.Id, 0, "No.", DemoHarness.User);
    var approved = await Service.ApproveAsync(answered.Id, DemoHarness.User);

    Assert.Equal(PlanState.Approved, approved.State);
    Assert.Equal("Does 06:00 still count as night?", Assert.Single(approved.Decisions).Question);
    Assert.Equal(plan.SubIssues.Select(s => s.Key), approved.SubIssues.Select(s => s.Key));
    Assert.Equal(subTasks, await SubTasksAsync());
  }

  [Fact]
  public async Task WriteAsync_WhenTheApprovalWasWithdrawn_ShouldWriteThePlanAgain()
  {
    var plan = await ApprovedAndStartedAsync();
    await Service.UnapproveAsync(plan.Id, DemoHarness.User);

    var again = await Service.WriteAsync("ACME-101", DemoHarness.User, again: true);

    Assert.Equal((plan.Id, PlanState.Drafted), (again.Id, again.State));
  }

  private async Task<int> SubTasksAsync() => (await _demo.Service<IIssueTracker>().ListIssuesAsync("ACME")).Count(i => i.ParentKey == "ACME-101");
}
