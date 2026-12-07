using Factory.Core.Bundles;
using Factory.Core.Configuration;
using Factory.Core.Execution;
using Factory.Core.TaskLoop;
using Factory.Executors.TaskLoop;
using Factory.Tests.Support;

namespace Factory.Tests.TaskLoop;

/// <summary>REQ-026: the loop of plan, task sessions, task reviews and fix rounds, on a real git repository.</summary>
public sealed class TaskLoopRunnerTests : IAsyncLifetime
{
  private readonly FactoryConfigCopy _copy = new();
  private readonly TempDirectory _temp = new();
  private DemoSourceRepository _source = null!;
  private FactoryConfig _config = null!;
  private ContextBundle _bundle = null!;

  public async Task InitializeAsync()
  {
    _source = await DemoSourceRepository.CreateAsync();
    _config = (await _copy.LoadAsync()).RequireValid();
    _bundle = BundleBuilder.Write(Path.Combine(_temp.Path, "bundle"), new BundleRequest(1, DemoSpecs.TicketOf("ACME-101"), DemoSpecs.Acme101Spec, ["src/Acme.Thermostat/Thermostat.cs"], "implement-in-tasks"), _config);
  }

  public async Task DisposeAsync()
  {
    await _source.DisposeAsync();
    _temp.Dispose();
    _copy.Dispose();
  }

  [Fact]
  public async Task RunAsync_WhenTwoTasksAreClean_ShouldBuildEachOnTheOneBeforeAndReturnBothChanges()
  {
    var executor = new ScriptedExecutor((_, _) => Done(NewFile("one.txt")), (_, _) => Done(NewFile("two.txt")));
    var reviewer = new ScriptedReviewer(Clean(), Clean());

    var result = await RunAsync(executor, reviewer, Plan(2));

    Assert.Equal(ExecutionStatus.Succeeded, result.Status);
    Assert.Contains("+++ b/one.txt", result.Patch);
    Assert.Contains("+++ b/two.txt", result.Patch);
    Assert.Equal(
      ["Plan: 2 tasks", "Task 1: implemented (round 0)", "Task 1: review: spec compliant", "Task 1: complete (review clean)",
       "Task 2: implemented (round 0)", "Task 2: review: spec compliant", "Task 2: complete (review clean)"],
      result.Report.StepsTaken);
    var (first, second) = (executor.Calls[0].Workspace, executor.Calls[1].Workspace);
    Assert.Equal(_source.BaseCommit, first.BaseCommit);
    Assert.NotEqual(first.BaseCommit, second.BaseCommit);
    Assert.Equal(0, (await Git.RunAsync(second.SourceRepository, "cat-file", "-e", $"{second.BaseCommit}:one.txt")).ExitCode);
    Assert.DoesNotContain("one.txt", reviewer.Requests[1].Diff);
  }

  [Fact]
  public async Task RunAsync_WhenTheReviewHasAnImportantFinding_ShouldFixItInAFreshSessionAndReviewTheWholeTaskAgain()
  {
    var finding = new TaskFinding(TaskFindingSeverity.Important, "one.txt", 1, "Missing the second line.");
    var executor = new ScriptedExecutor((_, _) => Done(NewFile("one.txt")), (_, _) => Done(NewFile("fix.txt")));
    var reviewer = new ScriptedReviewer(new TaskReview(false, [finding], 10), Clean());

    var result = await RunAsync(executor, reviewer, Plan(1));

    Assert.Equal(ExecutionStatus.Succeeded, result.Status);
    var fix = executor.Calls[1].Bundle;
    Assert.Equal(new TaskStep(1, 1), fix.Manifest.Step);
    Assert.Contains("Missing the second line.", fix.Prompt);
    Assert.NotEqual(executor.Calls[0].Workspace.Path, executor.Calls[1].Workspace.Path);
    Assert.Equal([finding], reviewer.Requests[1].PreviousFindings);
    Assert.Contains("one.txt", reviewer.Requests[1].Diff);
    Assert.Contains("fix.txt", reviewer.Requests[1].Diff);
    Assert.Contains("Task 1: fix round 1/2 (1 addressed, 0 open)", result.Report.StepsTaken);
  }

  [Fact]
  public async Task RunAsync_WhenImportantFindingsStayOpenAtTheCap_ShouldParkThemAsOpenQuestionsAndGoOn()
  {
    var finding = new TaskFinding(TaskFindingSeverity.Important, "one.txt", null, "Still fragile.");
    var executor = new ScriptedExecutor((_, _) => Done(NewFile("one.txt")), (_, _) => Done(NewFile("a.txt")), (_, _) => Done(NewFile("b.txt")), (_, _) => Done(NewFile("two.txt")));
    var reviewer = new ScriptedReviewer(Open(finding), Open(finding), Open(finding), Clean());

    var result = await RunAsync(executor, reviewer, Plan(2));

    Assert.Equal(ExecutionStatus.Succeeded, result.Status);
    Assert.Equal(4, executor.Calls.Count);
    Assert.Contains("Task 1: complete (1 parked)", result.Report.StepsTaken);
    Assert.Equal(["Task 1: review finding parked after the last fix round, please decide: important: one.txt: Still fragile."], result.Report.OpenQuestions);
  }

  [Fact]
  public async Task RunAsync_WhenACriticalFindingStaysOpenAtTheCap_ShouldFailWithoutTheNextTask()
  {
    var finding = new TaskFinding(TaskFindingSeverity.Critical, "one.txt", 2, "Wrong sign.");
    var executor = new ScriptedExecutor((_, _) => Done(NewFile("one.txt")), (_, _) => Done(NewFile("a.txt")), (_, _) => Done(NewFile("b.txt")));
    var reviewer = new ScriptedReviewer(Open(finding), Open(finding), Open(finding));

    var result = await RunAsync(executor, reviewer, Plan(2));

    Assert.Equal(ExecutionStatus.Failed, result.Status);
    Assert.Equal(3, executor.Calls.Count);
    Assert.Equal(["Task 1 did not pass its review after 2 fix rounds: critical: one.txt:2: Wrong sign."], result.Report.OpenQuestions);
  }

  [Fact]
  public async Task RunAsync_WhenTheReviewHasOnlyMinorFindings_ShouldDeferThemWithoutAFixRound()
  {
    var minor = new TaskFinding(TaskFindingSeverity.Minor, "one.txt", 1, "Could be shorter.");
    var executor = new ScriptedExecutor((_, _) => Done(NewFile("one.txt")));

    var result = await RunAsync(executor, new ScriptedReviewer(new TaskReview(true, [minor], 0)), Plan(1));

    Assert.Single(executor.Calls);
    Assert.Contains("Task 1: minor (deferred): minor: one.txt:1: Could be shorter.", result.Report.StepsTaken);
    Assert.Contains("Task 1: complete (review clean)", result.Report.StepsTaken);
  }

  [Fact]
  public async Task RunAsync_WhenThePlanHasMoreTasksThanAllowed_ShouldBlockWithoutAnySession()
  {
    var executor = new ScriptedExecutor();

    var result = await RunAsync(executor, new ScriptedReviewer(), Plan(9));

    Assert.Equal((ExecutionStatus.Blocked, ""), (result.Status, result.Patch));
    Assert.Empty(executor.Calls);
    Assert.Equal(["the plan has 9 tasks and the run type allows 8; split the ticket"], result.Report.OpenQuestions);
  }

  [Fact]
  public async Task RunAsync_WhenThePlannerAsksQuestions_ShouldBlockWithThem()
  {
    var result = await RunAsync(new ScriptedExecutor(), new ScriptedReviewer(), new TaskPlan([], ["Which night start?"], 5));

    Assert.Equal(ExecutionStatus.Blocked, result.Status);
    Assert.Equal(["Which night start?"], result.Report.OpenQuestions);
  }

  [Fact]
  public async Task RunAsync_WhenATaskSessionIsBlocked_ShouldEndBlockedWithItsQuestionAndTheEarlierTasks()
  {
    var blocked = Done("") with { Status = ExecutionStatus.Blocked, Report = new RunReport("Blocked.", ["What is 'night'?"], []) };
    var executor = new ScriptedExecutor((_, _) => Done(NewFile("one.txt")), (_, _) => blocked);

    var result = await RunAsync(executor, new ScriptedReviewer(Clean()), Plan(2));

    Assert.Equal(ExecutionStatus.Blocked, result.Status);
    Assert.Contains("+++ b/one.txt", result.Patch);
    Assert.Equal(["Task 2: What is 'night'?"], result.Report.OpenQuestions);
  }

  [Fact]
  public async Task RunAsync_WhenAllSessionsTogetherExceedTheTokenBudget_ShouldEndBudgetExceeded()
  {
    _bundle = _bundle with { Manifest = _bundle.Manifest with { Budget = new RunBudget(1_000, null, TimeSpan.FromMinutes(5)) } };
    var executor = new ScriptedExecutor((_, _) => Done(NewFile("one.txt"), tokens: 600), (_, _) => Done(NewFile("two.txt"), tokens: 600));

    var result = await RunAsync(executor, new ScriptedReviewer(Clean(), Clean()), Plan(2));

    Assert.Equal(ExecutionStatus.BudgetExceeded, result.Status);
    Assert.Equal(2, executor.Calls.Count);
  }

  [Fact]
  public async Task RunAsync_WhenATaskPatchDoesNotApply_ShouldFail()
  {
    var broken = "diff --git a/missing.txt b/missing.txt\n--- a/missing.txt\n+++ b/missing.txt\n@@ -1 +1 @@\n-old\n+new\n";
    var result = await RunAsync(new ScriptedExecutor((_, _) => Done(broken)), new ScriptedReviewer(), Plan(1));

    Assert.Equal(ExecutionStatus.Failed, result.Status);
    Assert.Contains("Task 1: the patch of round 0 does not apply", result.Report.StepsTaken);
  }

  [Fact]
  public async Task RunAsync_WhenReviewing_ShouldNeverHandTheReviewerTheImplementersReport()
  {
    const string claim = "I-CLAIM-EVERYTHING-IS-TESTED";
    var executor = new ScriptedExecutor((_, _) => Done(NewFile("one.txt")) with { Report = new RunReport(claim, [], [claim]) });
    var reviewer = new ScriptedReviewer(Clean());

    await RunAsync(executor, reviewer, Plan(1));

    var request = Assert.Single(reviewer.Requests);
    Assert.DoesNotContain(claim, string.Join("\n", request.Instructions, request.Task.Brief, request.Spec, request.Diff));
  }

  [Fact]
  public async Task RunAsync_WhenFinished_ShouldSumTokensPerSourceIncludingPlannerAndReviews()
  {
    var executor = new ScriptedExecutor((_, _) => Done(NewFile("one.txt"), tokens: 100), (_, _) => Done(NewFile("two.txt"), tokens: 50));

    var result = await RunAsync(executor, new ScriptedReviewer(Clean(7), Clean(8)), Plan(2, tokens: 30));

    Assert.Equal(
      [("planner", 30L), ("model", 150L), ("task-review", 15L)],
      result.TokenUsage.Select(t => (t.Source, t.Tokens)));
  }

  [Fact]
  public async Task RunAsync_WhenOnTheCopilotSdkExecutor_ShouldGiveEachTaskSessionACheckoutWithTheEarlierTasks()
  {
    // A quick test command keeps the test fast; the agent is scripted, the clone, checkout and diff are real.
    _bundle = _bundle with { Manifest = _bundle.Manifest with { TestCommand = "git --version" } };
    var sawTaskOne = false;
    var agent = new ScriptedAgent(async (request, host, _) =>
    {
      var second = File.Exists(Path.Combine(request.WorkspacePath, "one.txt"));
      sawTaskOne |= second;
      await ScriptedAgent.WriteAsync(request, host, second ? "two.txt" : "one.txt", "x\n");
    });
    var executor = new Factory.Executors.Copilot.CopilotSdkExecutor(agent, new Factory.Executors.Copilot.CopilotSdkOptions(), TimeProvider.System);
    var runner = new TaskLoopRunner(new FixedPlanner(Plan(2)), new ScriptedReviewer(Clean(), Clean()), TimeProvider.System);
    var workspace = new WorkspaceInfo(_source.Workspace(), "main", _source.BaseCommit, _source.Path);

    var result = await runner.RunAsync(new TaskLoopRequest(executor, _bundle, workspace, _config.RunType("implement-in-tasks"), _config.TaskLoop!, DemoSpecs.Acme101Spec, []), CancellationToken.None);

    Assert.Equal(ExecutionStatus.Succeeded, result.Status);
    Assert.True(sawTaskOne);
    Assert.Contains("+++ b/one.txt", result.Patch);
    Assert.Contains("+++ b/two.txt", result.Patch);
    Assert.Contains("# Task prompt: task 2 of 2, round 0", agent.Request!.Prompt);
  }

  [Fact]
  public async Task RunAsync_WhenSessionsUseTheBudget_ShouldGiveTheNextOnlyWhatIsLeft()
  {
    _bundle = _bundle with { Manifest = _bundle.Manifest with { Budget = new RunBudget(1_000, 10, TimeSpan.FromMinutes(5)) } };
    var executor = new ScriptedExecutor((_, _) => Done(NewFile("one.txt"), tokens: 300) with { PremiumRequests = 4 }, (_, _) => Done(NewFile("two.txt"), tokens: 100));

    var result = await RunAsync(executor, new ScriptedReviewer(Clean(50), Clean()), Plan(2, tokens: 100));

    Assert.Equal(ExecutionStatus.Succeeded, result.Status);
    Assert.Equal(new RunBudget(900, 10, TimeSpan.FromMinutes(5)), executor.Calls[0].Bundle.Manifest.Budget);
    Assert.Equal(new RunBudget(550, 6, TimeSpan.FromMinutes(5)), executor.Calls[1].Bundle.Manifest.Budget);
    Assert.Equal(4, result.PremiumRequests);
  }

  [Fact]
  public async Task RunAsync_WhenThePremiumRequestsOfAllSessionsReachTheLimit_ShouldEndBudgetExceededBeforeTheReview()
  {
    _bundle = _bundle with { Manifest = _bundle.Manifest with { Budget = new RunBudget(null, 10, TimeSpan.FromMinutes(5)) } };
    var executor = new ScriptedExecutor((_, _) => Done(NewFile("one.txt")) with { PremiumRequests = 6 }, (_, _) => Done(NewFile("two.txt")) with { PremiumRequests = 6 });
    var reviewer = new ScriptedReviewer(Clean(), Clean());

    var result = await RunAsync(executor, reviewer, Plan(2));

    Assert.Equal(ExecutionStatus.BudgetExceeded, result.Status);
    Assert.Single(reviewer.Requests);
    Assert.Contains("+++ b/two.txt", result.Patch);
  }

  [Fact]
  public async Task RunAsync_WhenATaskSessionChangesNothing_ShouldReviewAndGoOn()
  {
    var executor = new ScriptedExecutor((_, _) => Done(NewFile("one.txt")), (_, _) => Done(""));
    var reviewer = new ScriptedReviewer(Clean(), Clean());

    var result = await RunAsync(executor, reviewer, Plan(2));

    Assert.Equal(ExecutionStatus.Succeeded, result.Status);
    Assert.Contains("Task 2: no change (round 0)", result.Report.StepsTaken);
    Assert.Equal("", reviewer.Requests[1].Diff);
  }

  [Fact]
  public async Task RunAsync_WhenAPatchAppliesButChangesNothing_ShouldGoOnWithoutACommit()
  {
    var path = "src/Acme.Thermostat/Thermostat.cs";
    var lines = File.ReadLines(Path.Combine(_source.Path, path)).Take(3).ToList();
    var same = $"diff --git a/{path} b/{path}\n--- a/{path}\n+++ b/{path}\n@@ -1,3 +1,3 @@\n-{lines[0]}\n+{lines[0]}\n {lines[1]}\n {lines[2]}\n";
    var executor = new ScriptedExecutor((_, _) => Done(same), (_, _) => Done(NewFile("two.txt")));

    var result = await RunAsync(executor, new ScriptedReviewer(Clean(), Clean()), Plan(2));

    Assert.Equal(ExecutionStatus.Succeeded, result.Status);
    Assert.Equal(executor.Calls[0].Workspace.BaseCommit, executor.Calls[1].Workspace.BaseCommit);
  }

  [Fact]
  public async Task RunAsync_WhenTheRunsTimeIsUp_ShouldEndTimedOutAndKeepTheLedgerAndTheCommittedTasks()
  {
    var executor = new ScriptedExecutor((_, _) => Done(NewFile("one.txt"), tokens: 70), (_, _) => throw new OperationCanceledException());

    var result = await RunAsync(executor, new ScriptedReviewer(Clean()), Plan(2));

    Assert.Equal(ExecutionStatus.TimedOut, result.Status);
    Assert.Contains("Task 1: complete (review clean)", result.Report.StepsTaken);
    Assert.Contains("+++ b/one.txt", result.Patch);
    Assert.Contains(result.TokenUsage, t => t.Source == "model" && t.Tokens == 70);
  }

  [Fact]
  public async Task RunAsync_WhenTheExecutorCannotRunATaskLoop_ShouldThrow()
  {
    var executor = new ScriptedExecutor { ExecutorName = "teamcity" };

    await Assert.ThrowsAsync<ArgumentException>(() => RunAsync(executor, new ScriptedReviewer(), Plan(1)));
  }

  private Task<ExecutionResult> RunAsync(ScriptedExecutor executor, ScriptedReviewer reviewer, TaskPlan plan)
  {
    var runner = new TaskLoopRunner(new FixedPlanner(plan), reviewer, TimeProvider.System);
    var workspace = new WorkspaceInfo(_source.Workspace(), "main", _source.BaseCommit, _source.Path);
    var request = new TaskLoopRequest(executor, _bundle, workspace, _config.RunType("implement-in-tasks"), _config.TaskLoop!, DemoSpecs.Acme101Spec, ["criterion"]);
    return runner.RunAsync(request, CancellationToken.None);
  }

  private static TaskPlan Plan(int tasks, long tokens = 0) =>
    new(Enumerable.Range(1, tasks).Select(n => new PlannedTask(n, $"Task {n}", $"Brief {n}", [])).ToList(), [], tokens);

  private static TaskReview Clean(long tokens = 0) => new(true, [], tokens);

  private static TaskReview Open(TaskFinding finding) => new(true, [finding], 0);

  private static string NewFile(string path) =>
    $"diff --git a/{path} b/{path}\nnew file mode 100644\n--- /dev/null\n+++ b/{path}\n@@ -0,0 +1 @@\n+{path}\n";

  private static ExecutionResult Done(string patch, long tokens = 0) => new(
    ExecutionStatus.Succeeded, patch, new TestResults("dotnet test", 5, 0, 0, "ok"), new RunReport("done", [], []),
    [new TokenUsage { Source = "model", Tokens = tokens }], [], TimeSpan.FromMinutes(1));

  private sealed class FixedPlanner(TaskPlan plan) : ITaskPlanner
  {
    public Task<TaskPlan> PlanAsync(TaskPlanRequest request, CancellationToken ct = default) => Task.FromResult(plan);
  }

  private sealed class ScriptedReviewer(params TaskReview[] reviews) : ITaskReviewer
  {
    public List<TaskReviewRequest> Requests { get; } = [];

    public Task<TaskReview> ReviewAsync(TaskReviewRequest request, CancellationToken ct = default)
    {
      Requests.Add(request);
      return Task.FromResult(reviews[Requests.Count - 1]);
    }
  }

  private sealed class ScriptedExecutor(params Func<ContextBundle, WorkspaceInfo, ExecutionResult>[] steps) : IExecutor
  {
    public string ExecutorName { get; init; } = "fake";

    public string Name => ExecutorName;

    public List<(ContextBundle Bundle, WorkspaceInfo Workspace)> Calls { get; } = [];

    public Task<ExecutionResult> ExecuteAsync(ContextBundle bundle, WorkspaceInfo workspace, CancellationToken ct)
    {
      Calls.Add((bundle, workspace));
      return Task.FromResult(steps[Calls.Count - 1](bundle, workspace));
    }
  }
}
