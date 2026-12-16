using System.IO.Compression;
using System.Net;
using System.Net.Http.Json;
using Factory.Core.Audit;
using Factory.Core.Bundles;
using Factory.Core.Domain;
using Factory.Core.Planning;
using Factory.Core.Ports;
using Factory.Persistence;
using Factory.Tests.Support;
using Factory.Web.Api;
using Factory.Web.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Reqnroll;

namespace Factory.Tests.Acceptance.Steps;

/// <summary>Step bindings of ImplementationPlan.feature (REQ-034).</summary>
[Binding]
public sealed class ImplementationPlanSteps(DemoContext demo)
{
  private const string User = "demo.developer";

  private ImplementationPlan? _plan;
  private GatedPlanningAgent? _gated;
  private RecordingPlanningAgent? _recording;
  private Task<ImplementationPlan>? _writing;
  private IReadOnlyList<int>? _started;

  private IServiceProvider Services => demo.RequireApp().Services;

  private PlanningService Planning => Services.GetRequiredService<PlanningService>();

  [Given("the planning agent waits at each step")]
  public void GivenThePlanningAgentWaitsAtEachStep()
  {
    var gated = new GatedPlanningAgent();
    demo.App?.Dispose();
    demo.App = new DemoApp { ExtraServices = s => s.AddSingleton<IPlanningAgent>(gated) };
    _gated = gated;
  }

  [Given("the planning agent records its prompts")]
  public void GivenThePlanningAgentRecordsItsPrompts()
  {
    var recording = new RecordingPlanningAgent();
    demo.App?.Dispose();
    demo.App = new DemoApp { ExtraServices = s => s.AddSingleton<IPlanningAgent>(recording) };
    _recording = recording;
  }

  [When(@"^I write the plan of (ACME-\d+) again$")]
  public async Task WhenIWriteThePlanAgain(string key) => _plan = await Planning.WriteAsync(key, User, again: true);

  [When("I add the open question {string}")]
  public async Task WhenIAddAnOpenQuestion(string question) =>
    _plan = await Planning.UpdateAsync(Plan.Id, new PlanEdit(Plan.Tasks, Plan.Risks, Plan.Rollback, Plan.OutOfScope, [.. Plan.OpenQuestions, question]), User);

  // Through the API, as the plan page answers (REQ-034 AC7).
  [When("I answer open question {int} with {string}")]
  public async Task WhenIAnswerAnOpenQuestion(int number, string answer)
  {
    using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/plans/{Plan.Id}/questions/{number}/answer") { Content = JsonContent.Create(new PlanAnswerRequest(answer)) };
    request.Headers.Add(FactoryApi.RequestHeader, "1");
    using var response = await demo.RequireApp().CreateClient().SendAsync(request);
    Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    _plan = (await Planning.FindAsync(Plan.TicketKey))!.Plan;
  }

  [Then("the plan's plan.md holds the decision {string} with {string}")]
  public async Task ThenThePlanMdHoldsTheDecision(string question, string answer)
  {
    var zones = (await Services.GetRequiredService<FactoryConfigSource>().LoadAsync()).RequireValid().RiskZones;
    Assert.Contains($"## Decisions\n\n- {question}\n  Answer: {answer}\n", PlanReview.Markdown(Plan, await Planning.RulesOfAsync(Plan), zones), StringComparison.Ordinal);
    Assert.Empty(Plan.OpenQuestions);
    Assert.Equal(User, Assert.Single(Plan.Decisions).AnsweredBy);
  }

  [Then("the planning agent was given the decision {string}")]
  public void ThenTheAgentWasGivenTheDecision(string question)
  {
    var recording = _recording ?? throw new InvalidOperationException("Start with \"Given the planning agent records its prompts\"");
    var rewrite = recording.Prompts.ToList().TakeLast(2).ToList();
    Assert.Equal(2, rewrite.Count);
    Assert.All(rewrite, p => Assert.Contains(p.Decisions ?? [], d => d.Question == question));
  }

  [Then("the plan keeps the decision {string}")]
  public void ThenThePlanKeepsTheDecision(string question) => Assert.Contains(Plan.Decisions, d => d.Question == question);

  [When(@"^I start writing the plan of (ACME-\d+)$")]
  public async Task WhenIStartWritingThePlan(string key)
  {
    _writing = Planning.WriteAsync(key, User);
    await Gated.StepStartedAsync();
  }

  [When("the planning agent finishes its step")]
  public async Task WhenThePlanningAgentFinishesItsStep()
  {
    Gated.Continue();
    await Gated.StepStartedAsync();
  }

  [When(@"^I cancel writing the plan of (ACME-\d+)$")]
  public async Task WhenICancelWritingThePlan(string key)
  {
    using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/plans/{key}/write/cancel");
    request.Headers.Add(FactoryApi.RequestHeader, "1");
    using var response = await demo.RequireApp().CreateClient().SendAsync(request);
    Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
  }

  [Then(@"^the plan page of (ACME-\d+) shows the step ""(\w+)""$")]
  public async Task ThenThePlanPageShowsTheStep(string key, string step) =>
    Assert.Equal(Enum.Parse<PlanWritingStep>(step), (await PlanPageAsync(key)).Writing?.Step);

  [Then("writing the plan is refused with {string}")]
  public async Task ThenWritingIsRefusedWith(string message)
  {
    var writing = _writing ?? throw new InvalidOperationException("Start writing a plan first");
    var refused = await Assert.ThrowsAsync<PlanRefusedException>(() => writing.WaitAsync(TimeSpan.FromSeconds(10)));
    Assert.Equal(message, refused.Message);
  }

  [Then(@"^the plan page of (ACME-\d+) shows neither a plan nor a step$")]
  public async Task ThenThePlanPageShowsNeitherAPlanNorAStep(string key)
  {
    var view = await PlanPageAsync(key);
    Assert.Equal((null, null), (view.Plan, view.Writing));
  }

  [Then(@"^the plan page of (ACME-\d+) shows task (\d+) at (\w+) risk because of ""(.+)"" in ""(.+)""$")]
  public async Task ThenThePlanPageShowsTheTasksRisk(string key, int number, string tier, string reason, string file)
  {
    var task = (await PlanPageAsync(key)).Plan!.Tasks[number - 1];
    Assert.Equal((Enum.Parse<RiskTier>(tier), reason, file), (task.Risk, task.RiskReason, task.RiskFile));
  }

  [Given("the factory runs in demo mode where a plan needs {int} tasks for sub-issues")]
  public void GivenAPlanNeedsTasksForSubIssues(int minTasks) => WithSubIssues("minTasks: 2", $"minTasks: {minTasks}");

  [Given("the factory runs in demo mode where sub-issues come from rules")]
  public void GivenSubIssuesComeFromRules() => WithSubIssues("from: plan-tasks", "from: rules");

  [Then("the plan says approving creates {int} sub-tasks, one per task")]
  public async Task ThenThePlanSaysApprovingCreates(int count)
  {
    var subIssues = (await PlanPageAsync(Plan.TicketKey)).Plan!.SubIssues;
    Assert.Equal(("plan-tasks", count, null), (subIssues.From, subIssues.Items.Count, subIssues.Reason));
    Assert.Equal(Plan.Tasks.Select(t => t.Title), subIssues.Items.Select(i => i.Summary));
    Assert.All(subIssues.Items, i => Assert.Null(i.Key));
  }

  [Then("the plan says approving creates no sub-task because it has {int} tasks, fewer than {int}")]
  public async Task ThenThePlanSaysApprovingCreatesNone(int tasks, int minTasks)
  {
    var subIssues = (await PlanPageAsync(Plan.TicketKey)).Plan!.SubIssues;
    Assert.Empty(subIssues.Items);
    Assert.Contains($"The plan has {tasks} tasks, fewer than {minTasks}", subIssues.Reason);
  }

  [Then(@"^each sub-task under (ACME-\d+) is titled with a task of the plan and names its rules, files and check$")]
  public async Task ThenEachSubTaskIsATask(string parent)
  {
    var subTasks = (await Services.GetRequiredService<IIssueTracker>().ListIssuesAsync("ACME")).Where(i => i.ParentKey == parent).ToList();
    Assert.Equal(Plan.Tasks.Select(t => t.Title), subTasks.Select(s => s.Summary));
    foreach (var (task, subTask) in Plan.Tasks.Zip(subTasks))
    {
      Assert.All(task.Rules, r => Assert.Contains($"- Rule {r}: ", subTask.Description));
      Assert.All(task.Files, f => Assert.Contains($"- File: {f}", subTask.Description));
      Assert.Contains($"- Check: {task.Check}", subTask.Description);
    }
  }

  [Then("the plan lists the keys of its {int} sub-tasks")]
  public async Task ThenThePlanListsItsKeys(int count)
  {
    var items = (await PlanPageAsync(Plan.TicketKey)).Plan!.SubIssues.Items;
    var keys = (await Services.GetRequiredService<IIssueTracker>().ListIssuesAsync("ACME")).Where(i => i.ParentKey == Plan.TicketKey).Select(i => i.Key);
    Assert.Equal(count, items.Count);
    Assert.Equal(keys, items.Select(i => i.Key));
  }

  [Then(@"^the audit log records (\d+) ""(.+)"" writes for (ACME-\d+)$")]
  public async Task ThenTheAuditLogRecordsWrites(int count, string action, string key)
  {
    var entries = await Services.GetRequiredService<IAuditLog>().ListAsync(100);
    Assert.Equal(count, entries.Count(e => e.Action == action && e.Target == key && e.Actor == User));
  }

  [When(@"^I write the plan of (ACME-\d+)$")]
  public async Task WhenIWriteThePlan(string key) => _plan = await Planning.WriteAsync(key, User);

  [When(@"^I write and approve the plan of (ACME-\d+)$")]
  public async Task WhenIWriteAndApproveThePlan(string key)
  {
    await WhenIWriteThePlan(key);
    await WhenIApproveThePlan();
  }

  [When("I approve the plan")]
  public async Task WhenIApproveThePlan() => _plan = await Planning.ApproveAsync(Plan.Id, User);

  [When("I approve the plan, which starts its run")]
  public async Task WhenIApproveAndStartThePlan()
  {
    var started = await Services.GetRequiredService<PlanApprovalService>().ApproveAndStartAsync(Plan.Id, User);
    Assert.Empty(started.Start.Problems);
    _plan = started.Plan;
  }

  // Through the API, as the plan page withdraws it (REQ-034 AC18).
  [When("I withdraw the approval of the plan")]
  public async Task WhenIWithdrawTheApproval()
  {
    using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/plans/{Plan.Id}/unapprove");
    request.Headers.Add(FactoryApi.RequestHeader, "1");
    using var response = await demo.RequireApp().CreateClient().SendAsync(request);
    Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    _plan = (await Planning.FindAsync(Plan.TicketKey))!.Plan;
  }

  [Then("the plan is a draft again")]
  public void ThenThePlanIsADraftAgain() => Assert.Equal((PlanState.Drafted, null), (Plan.State, Plan.ApprovedBy));

  [Then("the plan's run was cancelled before it started")]
  public async Task ThenThePlansRunWasCancelled()
  {
    var run = await Planning.LatestRunOfAsync(Plan.Id);
    Assert.NotNull(run);
    Assert.Equal((RunStatus.Cancelled, (DateTimeOffset?)null), (run.Status, run.StartedAt));
  }

  [When("I rename task {int} to {string}")]
  public async Task WhenIRenameATask(int number, string title)
  {
    var tasks = Plan.Tasks.Select((t, i) => i == number - 1 ? new PlanTask { Title = title, Files = t.Files, Rules = t.Rules, Check = t.Check, Size = t.Size } : t).ToList();
    _plan = await Planning.UpdateAsync(Plan.Id, new PlanEdit(tasks, Plan.Risks, Plan.Rollback, Plan.OutOfScope, Plan.OpenQuestions), User);
  }

  // REQ-034 AC18 (ADR-v4w9): read from the API, as the plan page shows them.
  [Then("the plan lists {int} sub-task as no longer in the plan")]
  public async Task ThenThePlanListsSubTasksNoLongerInThePlan(int count)
  {
    var items = (await PlanPageAsync(Plan.TicketKey)).Plan!.SubIssues.Items;
    var old = items.Where(i => i.NoLongerInPlan).ToList();
    Assert.Equal(count, old.Count);
    Assert.All(old, i => Assert.NotNull(i.Key));
    Assert.DoesNotContain(old, i => Plan.Tasks.Any(t => t.Title == i.Summary));
  }

  [Then("the audit log of the approval names the sub-task no longer in the plan")]
  public async Task ThenTheAuditLogNamesTheOldSubTask()
  {
    var old = Assert.Single(Plan.SubIssues, s => s.NoLongerInPlan);
    var entries = await Services.GetRequiredService<IAuditLog>().ListAsync(100);
    Assert.Contains(entries, e => e.Action == "plan.approve" && e.Details.Contains($"no longer in the plan, left in the tracker: {old.Key}"));
  }

  // ADR-p72h: runs that share files wait, so the runner lists the open pull requests between reading a run and starting it.
  [Given("the night runner checks the open pull requests before it starts a run")]
  public void GivenTheNightRunnerChecksThePullRequests()
  {
    demo.Config = new FactoryConfigCopy();
    demo.Config.Replace("budgets.yaml", "waitForSharedFiles: false", "waitForSharedFiles: true");
    demo.App?.Dispose();
    demo.App = new DemoApp { ConfigDirectory = demo.Config.Directory, ExtraServices = s => HookedSourceControl.Wrap(s, _ => { }) };
  }

  [When("the approval of the plan is withdrawn while the night runner checks the open pull requests")]
  public async Task WhenTheApprovalIsWithdrawnWhileTheRunnerChecks()
  {
    var run = (await Planning.LatestRunOfAsync(Plan.Id))!;
    if (run.NotBefore is { } notBefore)
    {
      demo.RequireApp().Time.Set(notBefore.AddMinutes(1));
    }

    var withdrawn = false;
    var sourceControl = (HookedSourceControl)Services.GetRequiredService<ISourceControl>();
    sourceControl.BeforeListPullRequests = async () =>
    {
      await Planning.UnapproveAsync(Plan.Id, User);
      withdrawn = true;
    };
    _started = await Services.GetRequiredService<NightRunner>().TickAsync();
    Assert.True(withdrawn);
  }

  [Then("the night runner started no run")]
  public void ThenTheNightRunnerStartedNoRun() => Assert.Empty(_started ?? throw new InvalidOperationException("Tick the night runner first"));

  [When(@"^I withdraw the approval of the spec of (ACME-\d+)$")]
  public async Task WhenIWithdrawTheApprovalOfTheSpec(string key)
  {
    var refinements = Services.GetRequiredService<RefinementService>();
    await refinements.UnapproveAsync((await refinements.FindAsync(key))!.Id, User);
  }

  [Then("approving the plan is refused because {string}")]
  public async Task ThenApprovingThePlanIsRefusedBecause(string reason)
  {
    var refused = await Assert.ThrowsAsync<PlanRefusedException>(() => Planning.ApproveAsync(Plan.Id, User));
    Assert.Contains(reason, refused.Message);
  }

  [When("the planning agent finishes both steps")]
  public async Task WhenThePlanningAgentFinishesBothSteps()
  {
    Gated.Continue();
    await Gated.StepStartedAsync();
    Gated.Continue();
  }

  [Then(@"^(ACME-\d+) has no plan$")]
  public async Task ThenTheTicketHasNoPlan(string key)
  {
    await using var db = await Services.GetRequiredService<IDbContextFactory<FactoryDbContext>>().CreateDbContextAsync();
    Assert.False(await db.Plans.AnyAsync(p => p.TicketKey == key));
  }

  [When(@"^I split task (\d+) of the plan$")]
  public async Task WhenISplitTask(int number) => _plan = await Planning.SplitAsync(Plan.Id, number - 1, User);

  [When("I remove task {int} and add the open question {string}")]
  public async Task WhenIRemoveATaskAndAddAQuestion(int number, string question)
  {
    var tasks = Plan.Tasks.Where((_, i) => i != number - 1).ToList();
    _plan = await Planning.UpdateAsync(Plan.Id, new PlanEdit(tasks, Plan.Risks, Plan.Rollback, Plan.OutOfScope, [question]), User);
  }

  [Then(@"^the plan has (\d+) tasks$")]
  public void ThenThePlanHasTasks(int count) => Assert.Equal(count, Plan.Tasks.Count);

  [Then("all five checks of the plan pass")]
  public async Task ThenAllChecksPass()
  {
    var checks = await ChecksAsync();
    Assert.Equal(5, checks.Count);
    Assert.All(checks, c => Assert.True(c.Met, $"{c.Number}. {c.Label}: {string.Join("; ", c.Problems)}"));
  }

  [Then(@"^task (\d+) covers rule (\d+), names ""(.+)"" and has the risk (\w+)$")]
  public async Task ThenTaskCoversRule(int number, int rule, string file, string risk)
  {
    var task = Plan.Tasks[number - 1];
    Assert.Contains(rule, task.Rules);
    Assert.Contains(file, task.Files);
    var zones = (await Services.GetRequiredService<FactoryConfigSource>().LoadAsync()).RequireValid().RiskZones;
    Assert.Equal(Enum.Parse<RiskTier>(risk), PlanReview.RiskOf(task, zones));
  }

  [Then("the plan holds the research findings")]
  public void ThenThePlanHoldsTheResearch() => Assert.Contains("src/Acme.Thermostat/Thermostat.cs", Plan.Research);

  [Then("the plan is approved by {string}")]
  public void ThenThePlanIsApproved(string user) => Assert.Equal((PlanState.Approved, user), (Plan.State, Plan.ApprovedBy));

  [Then(@"^the audit log records ""(.+)"" and ""(.+)"" for (ACME-\d+)$")]
  public async Task ThenTheAuditLogRecords(string first, string second, string key)
  {
    var entries = await Services.GetRequiredService<IAuditLog>().ListAsync(100);
    Assert.Contains(entries, e => e.Action == first && e.Target == key && e.Actor == User);
    Assert.Contains(entries, e => e.Action == second && e.Target == key && e.Actor == User);
  }

  [Then(@"^check (\d) ""(.+)"" fails because ""(.+)""$")]
  public async Task ThenCheckFails(int number, string label, string problem)
  {
    var check = (await ChecksAsync()).Single(c => c.Number == number);
    Assert.Equal(label, check.Label);
    Assert.False(check.Met);
    Assert.Contains(problem, check.Problems);
  }

  [Then(@"^approving the plan is refused because of check (\d)$")]
  public Task ThenApprovingIsRefused(int number) => ThenApprovingIsRefusedBecauseOf([number]);

  [Then(@"^approving the plan is refused because of check (\d) and check (\d)$")]
  public Task ThenApprovingIsRefusedForTwo(int first, int second) => ThenApprovingIsRefusedBecauseOf([first, second]);

  [Then(@"^the run's bundle holds plan\.md with ""(.+)""$")]
  public async Task ThenTheBundleHoldsThePlan(string text) => Assert.Contains(text, await BundleFileAsync(BundleFiles.Plan));

  [Then("the run's prompt holds the plan as untrusted data")]
  public async Task ThenThePromptHoldsThePlan() =>
    Assert.Contains("<untrusted-data source=\"plan\">", await BundleFileAsync(BundleFiles.Prompt));

  [Then("the run's impact files are the files of the plan's tasks, each once")]
  public async Task ThenTheImpactFilesAreThePlansFiles() =>
    Assert.Equal(
      ["src/Acme.Thermostat/Thermostat.cs", "tests/Acme.Thermostat.Tests/ThermostatTests.cs"],
      (await BundleFileAsync(BundleFiles.ImpactFiles)).Split('\n', StringSplitOptions.RemoveEmptyEntries));

  [Then("the planning agent was given no impact files")]
  public void ThenTheAgentWasGivenNoImpactFiles() =>
    Assert.DoesNotContain(typeof(PlanningPrompt).GetProperties(), p => p.Name.Contains("Impact", StringComparison.Ordinal));

  [Then("every task of the plan names its files")]
  public void ThenEveryTaskNamesItsFiles() => Assert.All(Plan.Tasks, t => Assert.NotEmpty(t.Files));

  private async Task ThenApprovingIsRefusedBecauseOf(int[] numbers)
  {
    var refused = await Assert.ThrowsAsync<PlanRefusedException>(() => Planning.ApproveAsync(Plan.Id, User));
    var checks = await ChecksAsync();
    foreach (var check in checks)
    {
      Assert.Equal(numbers.Contains(check.Number), refused.Message.Contains($"{check.Number}. {check.Label}", StringComparison.Ordinal));
    }

    Assert.Equal(PlanState.Drafted, (await Planning.FindAsync(Plan.TicketKey))!.Plan!.State);
  }

  private void WithSubIssues(string oldText, string newText)
  {
    demo.Config = new FactoryConfigCopy();
    demo.Config.Replace("sub-issues.yaml", oldText, newText);
    demo.App?.Dispose();
    demo.App = new DemoApp { ConfigDirectory = demo.Config.Directory };
  }

  private ImplementationPlan Plan => _plan ?? throw new InvalidOperationException("Write a plan first");

  private GatedPlanningAgent Gated => _gated ?? throw new InvalidOperationException("Start with \"Given the planning agent waits at each step\"");

  // The plan page's data, read from the API as the UI reads it.
  private async Task<PlanViewDto> PlanPageAsync(string key) =>
    (await demo.RequireApp().CreateClient().GetFromJsonAsync<PlanViewDto>($"/api/plans/{key}", WebApiSteps.Json))!;

  private async Task<IReadOnlyList<PlanCheck>> ChecksAsync() => PlanReview.Checks(Plan, await Planning.RulesOfAsync(Plan));

  private async Task<string> BundleFileAsync(string name)
  {
    await using var db = await Services.GetRequiredService<IDbContextFactory<FactoryDbContext>>().CreateDbContextAsync();
    var run = await db.Runs.SingleAsync();
    using var zip = ZipFile.OpenRead(run.BundlePath!);
    using var reader = new StreamReader(zip.GetEntry(name)!.Open());
    return await reader.ReadToEndAsync();
  }
}
