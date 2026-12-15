using Factory.Core.Audit;
using Factory.Core.Domain;
using Factory.Core.Planning;
using Factory.Core.Runs;
using Factory.Executors.Fake;
using Factory.Tests.Support;
using Factory.Web.Hosting;
using Microsoft.Extensions.DependencyInjection;

namespace Factory.Tests.Web;

/// <summary>REQ-034: the planning service writes, edits, splits and approves plans, and refuses what would break the gate.</summary>
public sealed class PlanningServiceTests : IDisposable
{
  private readonly RecordingAgent _agent = new();
  private readonly DemoHarness _demo;

  public PlanningServiceTests() =>
    _demo = new DemoHarness(new DemoApp { ExtraServices = s => s.AddSingleton<IPlanningAgent>(_agent) });

  public void Dispose() => _demo.Dispose();

  private PlanningService Service => _demo.Service<PlanningService>();

  [Fact]
  public async Task WriteAsync_WhenTheSpecIsApproved_ShouldResearchThenPlanInTwoSessionsWithoutHiddenScenarios()
  {
    await _demo.ApproveSpecAsync("ACME-101");

    var plan = await Service.WriteAsync("ACME-101", DemoHarness.User);

    Assert.Equal(["research", "plan"], _agent.Calls.Select(c => c.Step));
    Assert.Contains("# Planning: research", _agent.Calls[0].Prompt.Instructions);
    Assert.Contains("# Planning: plan", _agent.Calls[1].Prompt.Instructions);
    Assert.Equal(
      ["The target is lowered at night: While it is between 22:00 and 05:59, the thermostat shall use a target 3 °C below the set target",
       "The set target applies by day: While it is between 06:00 and 21:59, the thermostat shall use the set target"],
      _agent.Calls[1].Prompt.Rules);
    Assert.DoesNotContain("Feature:", _agent.Calls[1].Prompt.Spec);
    // REQ-038: the visible scenarios, never the hidden one (the last example of rule 1).
    Assert.Contains("features/acme-101-the-target-is-lowered-at-night.feature:", _agent.Calls[1].Prompt.Features);
    Assert.Contains("When it is 23:00", _agent.Calls[1].Prompt.Features);
    Assert.DoesNotContain("05:59", _agent.Calls[1].Prompt.Features.Replace("22:00 and 05:59", ""));
    Assert.Equal((PlanState.Drafted, 2), (plan.State, plan.Tasks.Count));
    Assert.False(string.IsNullOrWhiteSpace(plan.Research));
  }

  [Fact]
  public async Task WriteAsync_WhenTheRunWillBeGraded_ShouldTellEverySessionTheFilesTheFactoryWrites()
  {
    // REQ-qj87 AC24: the paths the patch guard protects, so no task lists one.
    await _demo.ApproveSpecAsync("ACME-101");

    await Service.WriteAsync("ACME-101", DemoHarness.User);

    Assert.All(_agent.Calls, c => Assert.Contains("tests/Acme.Thermostat.Tests/Features/ACME-101/", c.Prompt.AcceptanceFiles ?? []));
  }

  [Fact]
  public async Task WriteAsync_WhenHiddenScenariosAreOff_ShouldNameNoFilesTheFactoryWrites()
  {
    // REQ-qj87 AC24, REQ-038 AC10: with hidden scenarios off nothing of the refinement grades the run.
    var agent = new RecordingPlanningAgent();
    using var demo = new DemoHarness(new DemoApp
    {
      Settings = { ["Factory:Scenarios:Hidden"] = "false" },
      ExtraServices = s => s.AddSingleton<IPlanningAgent>(agent),
    });
    await demo.ApproveSpecAsync("ACME-101");

    await demo.Service<PlanningService>().WriteAsync("ACME-101", DemoHarness.User);

    Assert.NotEmpty(agent.Prompts);
    Assert.All(agent.Prompts, p => Assert.Empty(p.AcceptanceFiles ?? []));
  }

  [Fact]
  public async Task WriteAsync_WhenADraftExists_ShouldReturnItUnlessAskedToWriteAgain()
  {
    await _demo.ApproveSpecAsync("ACME-101");
    var first = await Service.WriteAsync("ACME-101", DemoHarness.User);

    var same = await Service.WriteAsync("ACME-101", DemoHarness.User);
    var again = await Service.WriteAsync("ACME-101", DemoHarness.User, again: true);

    Assert.Equal(first.Id, same.Id);
    Assert.Equal(first.Id, again.Id);
    Assert.Equal(4, _agent.Calls.Count);
    var audit = await _demo.Service<IAuditLog>().ListAsync(50);
    Assert.Contains(audit, e => e.Action == "plan.rewrite");
  }

  [Fact]
  public async Task WriteAsync_WhenTheSpecIsNotApproved_ShouldRefuse()
  {
    var refused = await Assert.ThrowsAsync<PlanRefusedException>(() => Service.WriteAsync("ACME-103", DemoHarness.User));

    Assert.Equal("ACME-103 has no approved refinement; approve its spec first.", refused.Message);
  }

  [Fact]
  public async Task WriteAsync_WhenThePlanIsApproved_ShouldRefuseAndChangeNothing()
  {
    await _demo.ApproveAsync("ACME-101");

    await Assert.ThrowsAsync<PlanRefusedException>(() => Service.WriteAsync("ACME-101", DemoHarness.User, again: true));
    var view = (await Service.FindAsync("ACME-101"))!;
    Assert.Equal(PlanState.Approved, view.Plan!.State);
  }

  [Fact]
  public async Task UpdateAsync_WhenThePlanIsApproved_ShouldRefuse()
  {
    await _demo.ApproveAsync("ACME-101");
    var plan = (await Service.FindAsync("ACME-101"))!.Plan!;

    var refused = await Assert.ThrowsAsync<PlanRefusedException>(() => Service.UpdateAsync(plan.Id, new PlanEdit([], "", "", "", []), DemoHarness.User));

    Assert.Equal("The plan is approved; it is not changed again.", refused.Message);
  }

  [Fact]
  public async Task UpdateAsync_WhenEdited_ShouldTidyTasksAndDropBlankQuestions()
  {
    await _demo.ApproveSpecAsync("ACME-101");
    var plan = await Service.WriteAsync("ACME-101", DemoHarness.User);
    var task = new PlanTask { Title = " One ", Files = ["src/A.cs", "src/A.cs"], Rules = [2, 1], Check = "ok", Size = TaskSize.S };

    var edited = await Service.UpdateAsync(plan.Id, new PlanEdit([task], " r ", "b", "o", ["", " Why? "]), DemoHarness.User);

    Assert.Equal(("One", "src/A.cs", "1,2", "r", "Why?"), (edited.Tasks[0].Title, Assert.Single(edited.Tasks[0].Files), string.Join(',', edited.Tasks[0].Rules), edited.Risks, Assert.Single(edited.OpenQuestions)));
  }

  [Fact]
  public async Task AnswerAsync_WhenAnOpenQuestionIsAnswered_ShouldMakeItADecisionOfThePlan()
  {
    // REQ-034 AC7: the approved refinement takes no more answers; the plan does.
    await _demo.ApproveSpecAsync("ACME-101");
    var plan = await Service.WriteAsync("ACME-101", DemoHarness.User);
    plan = await Service.UpdateAsync(plan.Id, new PlanEdit(plan.Tasks, plan.Risks, plan.Rollback, plan.OutOfScope, ["Which room?", "Is 06:00 night?"]), DemoHarness.User);

    var answered = await Service.AnswerAsync(plan.Id, 1, " No. ", DemoHarness.User);

    Assert.Equal(["Which room?"], answered.OpenQuestions);
    var decision = Assert.Single(answered.Decisions);
    Assert.Equal(("Is 06:00 night?", "No.", DemoHarness.User), (decision.Question, decision.Answer, decision.AnsweredBy));
  }

  [Fact]
  public async Task AnswerAsync_WhenTheAnswerIsBlankOrTheQuestionUnknown_ShouldRefuseAndKeepTheQuestion()
  {
    await _demo.ApproveSpecAsync("ACME-101");
    var plan = await Service.WriteAsync("ACME-101", DemoHarness.User);
    plan = await Service.UpdateAsync(plan.Id, new PlanEdit(plan.Tasks, plan.Risks, plan.Rollback, plan.OutOfScope, ["Which room?"]), DemoHarness.User);

    await Assert.ThrowsAsync<PlanRefusedException>(() => Service.AnswerAsync(plan.Id, 0, "  ", DemoHarness.User));
    await Assert.ThrowsAsync<KeyNotFoundException>(() => Service.AnswerAsync(plan.Id, 1, "Kitchen", DemoHarness.User));

    Assert.Equal(["Which room?"], (await Service.FindAsync("ACME-101"))!.Plan!.OpenQuestions);
  }

  [Fact]
  public async Task WriteAsync_WhenWrittenAgainAfterAnAnswer_ShouldKeepTheDecisionAndNotAskItAgain()
  {
    await _demo.ApproveSpecAsync("ACME-101");
    var plan = await Service.WriteAsync("ACME-101", DemoHarness.User);
    plan = await Service.UpdateAsync(plan.Id, new PlanEdit(plan.Tasks, plan.Risks, plan.Rollback, plan.OutOfScope, ["Which room?"]), DemoHarness.User);
    await Service.AnswerAsync(plan.Id, 0, "Kitchen", DemoHarness.User);

    var rewritten = await Service.WriteAsync("ACME-101", DemoHarness.User, again: true);

    Assert.Equal("Which room?", Assert.Single(rewritten.Decisions).Question);
    Assert.All(_agent.Calls.TakeLast(2), c => Assert.Equal("Kitchen", Assert.Single(c.Prompt.Decisions ?? []).Answer));
  }

  [Fact]
  public async Task SplitAsync_WhenThePartsLoseARule_ShouldRefuseAndKeepTheTask()
  {
    await _demo.ApproveSpecAsync("ACME-101");
    var plan = await Service.WriteAsync("ACME-101", DemoHarness.User);
    plan = await Service.UpdateAsync(plan.Id, new PlanEdit([new PlanTask { Title = "All", Files = ["src/A.cs"], Rules = [1, 2], Check = "ok", Size = TaskSize.L }], "r", "b", "o", []), DemoHarness.User);
    _agent.SplitResult = [new PlanTask { Title = "Half", Files = ["src/A.cs"], Rules = [1], Size = TaskSize.S }];

    var refused = await Assert.ThrowsAsync<PlanRefusedException>(() => Service.SplitAsync(plan.Id, 0, DemoHarness.User));

    Assert.Equal("The agent's split loses rule 2; edit the task by hand.", refused.Message);
    Assert.Equal("All", Assert.Single((await Service.FindAsync("ACME-101"))!.Plan!.Tasks).Title);
  }

  [Fact]
  public async Task SplitAsync_WhenAPartHasNoCheck_ShouldKeepTheTasksCheckInItsPlace()
  {
    await _demo.ApproveSpecAsync("ACME-101");
    var plan = await Service.WriteAsync("ACME-101", DemoHarness.User);
    _agent.SplitResult = [new PlanTask { Title = "A", Files = ["src/A.cs"], Rules = [1], Size = TaskSize.S }, new PlanTask { Title = "B", Files = ["src/B.cs"], Rules = [1], Check = "B passes", Size = TaskSize.S }];

    var split = await Service.SplitAsync(plan.Id, 0, DemoHarness.User);

    Assert.Equal(["A", "B", plan.Tasks[1].Title], split.Tasks.Select(t => t.Title));
    Assert.Equal([plan.Tasks[0].Check, "B passes"], split.Tasks.Take(2).Select(t => t.Check));
  }

  [Fact]
  public async Task SplitAsync_WhenTheTaskDoesNotExist_ShouldBeNotFound()
  {
    await _demo.ApproveSpecAsync("ACME-101");
    var plan = await Service.WriteAsync("ACME-101", DemoHarness.User);

    await Assert.ThrowsAsync<KeyNotFoundException>(() => Service.SplitAsync(plan.Id, 9, DemoHarness.User));
  }

  [Fact]
  public async Task ApprovedPlans_WhenTheTicketIsRefinedAgain_ShouldNoLongerCountTheOldPlan()
  {
    // REQ-034 AC8: a plan belongs to one approved refinement.
    await _demo.ApproveAsync("ACME-101");
    await _demo.ApproveSpecAsync("ACME-101");

    var view = (await Service.FindAsync("ACME-101"))!;
    var planning = _demo.Service<RunPlanningService>();
    var outcome = await planning.PlanAsync(new PlanRequest(["ACME-101"], "implement-ticket", ["v2"], FakeExecutor.ExecutorName, await planning.TonightAsync(), DemoHarness.User, _demo.App.Time.GetUtcNow()));

    Assert.Null(view.Plan);
    Assert.Contains("ACME-101 has no approved plan", outcome.Problems);
  }

  [Fact]
  public async Task ListAsync_WhenSpecsAreApproved_ShouldListEachWithItsPlan()
  {
    await _demo.ApproveAsync("ACME-101");
    await _demo.ApproveSpecAsync("ACME-102");

    var rows = await Service.ListAsync();

    Assert.Equal([("ACME-101", PlanState.Approved), ("ACME-102", (PlanState?)null)], rows.Select(r => (r.Refinement.TicketKey, r.Plan?.State)));
  }

  /// <summary>The demo agent, recording what each session was given.</summary>
  private sealed class RecordingAgent : IPlanningAgent
  {
    private readonly DemoPlanningAgent _demo = new();

    public List<(string Step, PlanningPrompt Prompt)> Calls { get; } = [];

    public IReadOnlyList<PlanTask>? SplitResult { get; set; }

    public Task<string> ResearchAsync(PlanningPrompt prompt, CancellationToken ct = default)
    {
      Calls.Add(("research", prompt));
      return _demo.ResearchAsync(prompt, ct);
    }

    public Task<PlanProposal> PlanAsync(PlanningPrompt prompt, string research, CancellationToken ct = default)
    {
      Calls.Add(("plan", prompt));
      return _demo.PlanAsync(prompt, research, ct);
    }

    public Task<IReadOnlyList<PlanTask>> SplitAsync(PlanningPrompt prompt, PlanTask task, CancellationToken ct = default)
    {
      Calls.Add(("split", prompt));
      return SplitResult is null ? _demo.SplitAsync(prompt, task, ct) : Task.FromResult(SplitResult);
    }
  }
}
