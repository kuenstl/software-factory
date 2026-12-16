using Factory.Connectors.Fakes;
using Factory.Core;
using Factory.Core.Audit;
using Factory.Core.Domain;
using Factory.Core.Ports;
using Factory.Core.Runs;
using Factory.Persistence;
using Factory.Tests.Support;
using Factory.Web.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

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

  [Fact]
  public async Task ApproveAsync_WhenTheWithdrawnPlanGotANewTask_ShouldWriteItsSubTaskAndListTheOldOne()
  {
    // REQ-034 AC18 (ADR-v4w9).
    var plan = await ApprovedAndStartedAsync();
    Assert.Equal(2, await SubTasksAsync());
    var old = plan.SubIssues[1];
    await Service.UnapproveAsync(plan.Id, DemoHarness.User);
    var tasks = plan.Tasks.Select((t, i) => i == 1 ? new PlanTask { Title = "Show the night setback", Files = t.Files, Rules = t.Rules, Check = t.Check, Size = t.Size } : t).ToList();
    var edited = await Service.UpdateAsync(plan.Id, new PlanEdit(tasks, plan.Risks, plan.Rollback, plan.OutOfScope, []), DemoHarness.User);

    var preview = await Service.SubIssuesOfAsync(edited);
    var approved = await Service.ApproveAsync(plan.Id, DemoHarness.User);

    // The page says before approval what approving again writes.
    Assert.Equal(
      [(plan.SubIssues[0].Summary, plan.SubIssues[0].Key, false), ("Show the night setback", null, false), (old.Summary, old.Key, true)],
      preview.SubIssues.Select(s => (s.Summary, s.Key, s.NoLongerInPlan)).ToList());
    Assert.Equal(3, await SubTasksAsync());
    Assert.Equal(
      [(plan.SubIssues[0].Key, false), (approved.SubIssues[1].Key, false), (old.Key, true)],
      approved.SubIssues.Select(s => (s.Key, s.NoLongerInPlan)).ToList());
    Assert.Equal("Show the night setback", approved.SubIssues[1].Summary);
    var audit = await _demo.Service<IAuditLog>().ListAsync(50);
    Assert.Contains(audit, e => e.Action == "plan.approve" && e.Details.Contains($"no longer in the plan, left in the tracker: {old.Key}"));
  }

  [Fact]
  public async Task ApproveAsync_WhenTheSpecWasWithdrawn_ShouldRefuseAndWriteNoSubTask()
  {
    // REQ-034 AC5 (ADR-p72h).
    await _demo.ApproveSpecAsync("ACME-101");
    var plan = await Service.WriteAsync("ACME-101", DemoHarness.User);
    var refinements = _demo.Service<RefinementService>();
    await refinements.UnapproveAsync((await refinements.FindAsync("ACME-101"))!.Id, DemoHarness.User);

    var refused = await Assert.ThrowsAsync<PlanRefusedException>(() => Service.ApproveAsync(plan.Id, DemoHarness.User));

    Assert.Contains("approve the spec again first", refused.Message);
    Assert.Equal(0, await SubTasksAsync());
  }

  [Fact]
  public async Task UpdateAsync_WhenAPersonWritesAnAbsolutePathInsideTheRepository_ShouldSaveTheRepositoryPath()
  {
    // REQ-034 AC4.2: the person's edit is tidied with the source repository, as the agent's paths are.
    await _demo.ApproveSpecAsync("ACME-101");
    var plan = await Service.WriteAsync("ACME-101", DemoHarness.User);
    var options = _demo.Service<IOptions<FactoryOptions>>().Value;
    var repository = Path.GetFullPath(options.SourceRepository, _demo.Service<IHostEnvironment>().ContentRootPath);
    var windows = repository.Replace('/', '\\') + @"\src\Acme.Thermostat\Thermostat.cs";
    var tasks = plan.Tasks.Select((t, i) => i == 0 ? new PlanTask { Title = t.Title, Files = [windows, Path.Combine(repository, "src", "Acme.Thermostat", "Night.cs")], Rules = t.Rules, Check = t.Check, Size = t.Size } : t).ToList();

    var edited = await Service.UpdateAsync(plan.Id, new PlanEdit(tasks, plan.Risks, plan.Rollback, plan.OutOfScope, []), DemoHarness.User);

    Assert.Equal(["src/Acme.Thermostat/Thermostat.cs", "src/Acme.Thermostat/Night.cs"], edited.Tasks[0].Files);
  }

  private async Task<int> SubTasksAsync() => (await _demo.Service<IIssueTracker>().ListIssuesAsync("ACME")).Count(i => i.ParentKey == "ACME-101");
}
