using Factory.Core.Audit;
using Factory.Core.Domain;
using Factory.Core.Runs;
using Factory.Executors.Fake;
using Factory.Persistence;
using Factory.Web.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Reqnroll;

namespace Factory.Tests.Acceptance.Steps;

/// <summary>Step bindings of RunStart.feature (REQ-003 AC1, AC10 and AC11, REQ-034 AC11, REQ-010 AC10).</summary>
[Binding]
public sealed class RunStartSteps(DemoContext demo)
{
  private const string User = "demo.developer";

  private PlanOutcome? _outcome;

  private IServiceProvider Services => demo.RequireApp().Services;

  private PlanningService Planning => Services.GetRequiredService<PlanningService>();

  [Then("the plan starts the run type {word}")]
  public async Task ThenThePlanStartsTheRunType(string runType) => Assert.Equal(runType, (await LatestPlanAsync()).RunType);

  [When("I approve and start the plan")]
  public async Task WhenIApproveAndStartThePlan() =>
    _outcome = (await Services.GetRequiredService<PlanApprovalService>().ApproveAndStartAsync((await LatestPlanAsync()).Id, User)).Start;

  [When("I start the plan's run again")]
  public async Task WhenIStartThePlanAgain() =>
    _outcome = (await Services.GetRequiredService<PlanApprovalService>().StartAsync((await LatestPlanAsync()).Id, User)).Start;

  [When("I change the plan's run type to {word}")]
  public async Task WhenIChangeTheRunType(string runType) => await Planning.SetRunTypeAsync((await LatestPlanAsync()).Id, runType, User);

  [Then("changing the plan's run type to {word} is refused")]
  public async Task ThenChangingTheRunTypeIsRefused(string runType)
  {
    var plan = await LatestPlanAsync();
    await Assert.ThrowsAsync<PlanRefusedException>(() => Planning.SetRunTypeAsync(plan.Id, runType, User));
    Assert.Equal("implement-ticket", (await LatestPlanAsync()).RunType);
  }

  [Then("approving the plan again is refused")]
  public async Task ThenApprovingAgainIsRefused() =>
    await Assert.ThrowsAsync<PlanRefusedException>(async () => await Services.GetRequiredService<PlanApprovalService>().ApproveAndStartAsync((await LatestPlanAsync()).Id, User));

  [Given("the night already holds its limit of runs")]
  public async Task GivenTheNightIsFull()
  {
    var config = (await Services.GetRequiredService<FactoryConfigSource>().LoadAsync()).RequireValid();
    var night = await Services.GetRequiredService<RunPlanningService>().TonightAsync();
    await using var db = await Contexts.CreateDbContextAsync();
    for (var i = 0; i < config.Budgets.Night.MaxRunsPerNight; i++)
    {
      // Finished runs: they count toward the night's limit, and the scheduler leaves them alone.
      db.Runs.Add(new Run { TicketKey = "ACME-106", RunType = "tech-debt-scan", PromptVersion = "v1", Executor = FakeExecutor.ExecutorName, Status = RunStatus.Succeeded, Night = night, PlannedBy = User });
    }

    await db.SaveChangesAsync();
  }

  [When("the night's runs are removed")]
  public async Task WhenTheNightsRunsAreRemoved()
  {
    await using var db = await Contexts.CreateDbContextAsync();
    await db.Runs.ExecuteDeleteAsync();
  }

  [Then("the start is refused because {string}")]
  public void ThenTheStartIsRefused(string problem)
  {
    Assert.False(Outcome.Accepted);
    Assert.Contains(Outcome.Problems, p => p.Contains(problem, StringComparison.Ordinal));
  }

  [When(@"^I press the button ([\w-]+) for (ACME-\d+)$")]
  public async Task WhenIPressTheButton(string runType, string key) =>
    _outcome = await Services.GetRequiredService<RunPlanningService>().StartReportAsync(runType, key, User);

  [Then("the button is refused because {string}")]
  public void ThenTheButtonIsRefused(string problem) => ThenTheStartIsRefused(problem);

  [Then(@"^one run of (ACME-\d+) is planned with ([\w-]+) (v\d+) on the fake executor$")]
  public async Task ThenOneRunIsPlanned(string key, string runType, string version)
  {
    Assert.True(Outcome.Accepted, string.Join("; ", Outcome.Problems));
    var run = Assert.Single(await RunsAsync(), r => r.TicketKey == key);
    Assert.Equal((runType, version, FakeExecutor.ExecutorName, RunStatus.Planned), (run.RunType, run.PromptVersion, run.Executor, run.Status));
  }

  [Then("the run belongs to the plan")]
  public async Task ThenTheRunBelongsToThePlan() => Assert.Equal((await LatestPlanAsync()).Id, Assert.Single(await RunsAsync()).PlanId);

  [Then("the plan is now approved by {string}")]
  public async Task ThenThePlanIsNowApproved(string user)
  {
    var plan = await LatestPlanAsync();
    Assert.Equal((PlanState.Approved, user), (plan.State, plan.ApprovedBy));
  }

  [Then(@"^(\d+) run is planned$")]
  public async Task ThenRunsArePlanned(int count) => Assert.Equal(count, (await RunsAsync()).Count);

  [Then(@"^the audit log records ""([^""]+)"" for (ACME-\d+)$")]
  public async Task ThenTheAuditLogRecords(string action, string key) =>
    Assert.Contains(await Services.GetRequiredService<IAuditLog>().ListAsync(100), e => e.Action == action && e.Target == key && e.Actor == User);

  [When(@"^the plan's run ends (Failed|Cancelled)$")]
  public async Task WhenThePlansRunEnds(RunStatus status)
  {
    await using var db = await Contexts.CreateDbContextAsync();
    var run = await db.Runs.SingleAsync();
    run.Status = status;
    await db.SaveChangesAsync();
  }

  [When(@"^I run the (failed|cancelled) run again$")]
  public async Task WhenIRunTheEndedRunAgain(string status) =>
    _outcome = await Services.GetRequiredService<RunPlanningService>().RunAgainAsync(
      (await RunsAsync()).First(r => r.Status.ToString().Equals(status, StringComparison.OrdinalIgnoreCase)).Id, User);

  [When("I run the plan's run again")]
  public async Task WhenIRunThePlansRunAgain() =>
    _outcome = await Services.GetRequiredService<RunPlanningService>().RunAgainAsync((await RunsAsync())[^1].Id, User);

  [Then(@"^(\d+) runs of (ACME-\d+) exist$")]
  public async Task ThenRunsOfTheTicketExist(int count, string key) => Assert.Equal(count, (await RunsAsync()).Count(r => r.TicketKey == key));

  [Then(@"^the new run of (ACME-\d+) is planned with ([\w-]+) (v\d+) on the fake executor$")]
  public async Task ThenTheNewRunIsPlanned(string key, string runType, string version)
  {
    Assert.True(Outcome.Accepted, string.Join("; ", Outcome.Problems));
    var run = (await RunsAsync())[^1];
    Assert.Equal((key, runType, version, FakeExecutor.ExecutorName, RunStatus.Planned), (run.TicketKey, run.RunType, run.PromptVersion, run.Executor, run.Status));
    Assert.Equal(run.Id, Assert.Single(Outcome.Runs).Id);
  }

  [Then("the new run belongs to the plan")]
  public async Task ThenTheNewRunBelongsToThePlan() => Assert.Equal((await LatestPlanAsync()).Id, (await RunsAsync())[^1].PlanId);

  [Then("the audit log records {string} for the new run")]
  public async Task ThenTheAuditLogRecordsForTheNewRun(string action)
  {
    var runs = await RunsAsync();
    Assert.Contains(
      await Services.GetRequiredService<IAuditLog>().ListAsync(100),
      e => e.Action == action && e.Target == $"run {runs[^1].Id}" && e.Actor == User && e.Details.Contains($"run {runs[0].Id} again", StringComparison.Ordinal));
  }

  [When("I stop the plan's run")]
  public async Task WhenIStopThePlansRun() => await Services.GetRequiredService<NightRunner>().StopAsync((await RunsAsync())[0].Id, User);

  [Then("the plan's run is stopped with the summary {string}")]
  public async Task ThenThePlansRunIsStopped(string summary)
  {
    await using var db = await Contexts.CreateDbContextAsync();
    var run = await db.Runs.Include(r => r.Result).OrderBy(r => r.Id).FirstAsync();
    Assert.Equal((RunStatus.Cancelled, summary, null), (run.Status, run.Result!.Summary, run.Result.FailureCategory));
  }

  [Then("the stopped run's report counts as read")]
  public async Task ThenTheStoppedRunsReportCountsAsRead()
  {
    var run = (await RunsAsync())[0];
    Assert.Equal((User, false), (run.ReportReadBy, Attention.ReportUnread(run)));
  }

  [Then("the audit log records {string} for the stopped run")]
  public async Task ThenTheAuditLogRecordsForTheStoppedRun(string action)
  {
    var id = (await RunsAsync())[0].Id;
    Assert.Contains(await Services.GetRequiredService<IAuditLog>().ListAsync(100), e => e.Action == action && e.Target == $"run {id}" && e.Actor == User);
  }

  [Then("the night starts no run")]
  public async Task ThenTheNightStartsNoRun() => Assert.Empty(await Services.GetRequiredService<NightRunner>().TickAsync());

  [Then("stopping the plan's run is refused because {string}")]
  public async Task ThenStoppingIsRefused(string reason)
  {
    var id = (await RunsAsync())[0].Id;
    var refusal = await Assert.ThrowsAsync<InvalidOperationException>(() => Services.GetRequiredService<NightRunner>().StopAsync(id, User));
    Assert.Contains(reason, refusal.Message, StringComparison.Ordinal);
  }

  [Then("running it again is refused because {string}")]
  public void ThenRunningItAgainIsRefused(string problem) => ThenTheStartIsRefused(problem);

  private PlanOutcome Outcome => _outcome ?? throw new InvalidOperationException("Start a run first");

  private IDbContextFactory<FactoryDbContext> Contexts => Services.GetRequiredService<IDbContextFactory<FactoryDbContext>>();

  private async Task<ImplementationPlan> LatestPlanAsync()
  {
    await using var db = await Contexts.CreateDbContextAsync();
    return await db.Plans.AsNoTracking().OrderByDescending(p => p.Id).FirstAsync();
  }

  private async Task<List<Run>> RunsAsync()
  {
    await using var db = await Contexts.CreateDbContextAsync();
    return await db.Runs.AsNoTracking().OrderBy(r => r.Id).ToListAsync();
  }
}
