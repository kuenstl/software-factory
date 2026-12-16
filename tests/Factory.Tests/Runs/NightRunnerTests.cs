using Factory.Connectors.Fakes;
using Factory.Core.Audit;
using Factory.Core.Bundles;
using Factory.Core.Domain;
using Factory.Core.Execution;
using Factory.Core.Ports;
using Factory.Core.Review;
using Factory.Core.Runs;
using Factory.Core.Verification;
using Factory.Executors.BuildAgent;
using Factory.Executors.Fake;
using Factory.Persistence;
using Factory.Tests.Support;
using Factory.Web.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Factory.Tests.Runs;

/// <summary>REQ-004 and REQ-005: runs end in a final state whatever happens after they start.</summary>
public sealed class NightRunnerTests
{
  /// <summary>A reviewer whose session times out on its own (not because the factory stops).</summary>
  private sealed class TimingOutReviewer : IHunkReviewer
  {
    public Task<HunkReview> ReviewAsync(HunkReviewRequest request, CancellationToken ct = default) => throw new TaskCanceledException("The reviewer session timed out");
  }

  [Fact]
  public async Task RecoverAsync_WhenARunWasLeftRunning_ShouldEndItAsCancelledInfrastructure()
  {
    using var app = new DemoApp();
    var contexts = app.Services.GetRequiredService<IDbContextFactory<FactoryDbContext>>();
    await using (var db = await contexts.CreateDbContextAsync())
    {
      db.Runs.Add(new Run { TicketKey = "ACME-101", RunType = "implement-ticket", PromptVersion = "v2", Executor = "fake", Status = RunStatus.Running, Night = new DateOnly(2026, 11, 19) });
      await db.SaveChangesAsync();
    }

    var ended = await app.Services.GetRequiredService<NightRunner>().RecoverAsync();

    await using var check = await contexts.CreateDbContextAsync();
    var run = await check.Runs.Include(r => r.Result).SingleAsync(r => r.Id == Assert.Single(ended));
    Assert.Equal((RunStatus.Cancelled, FailureCategory.Infrastructure, NightRunner.Interrupted), (run.Status, run.Result!.FailureCategory!.Value, run.Result.Summary));
  }

  /// <summary>Jira that accepts every write but the pull request comment.</summary>
  private sealed class FailingPullRequestComments(IIssueTracker inner) : IIssueTracker
  {
    public Task<IReadOnlyList<Issue>> ListIssuesAsync(string projectKey, CancellationToken ct = default) => inner.ListIssuesAsync(projectKey, ct);

    public Task<Issue?> GetIssueAsync(string key, CancellationToken ct = default) => inner.GetIssueAsync(key, ct);

    public Task<IssueComment> AddCommentAsync(string issueKey, string body, CancellationToken ct = default) =>
      body.Contains("pull request", StringComparison.Ordinal) ? throw new InvalidOperationException("Jira is down") : inner.AddCommentAsync(issueKey, body, ct);

    public Task<Issue> CreateSubTaskAsync(string parentKey, string summary, string description, CancellationToken ct = default) => inner.CreateSubTaskAsync(parentKey, summary, description, ct);

    public Task<Issue> CreateIssueAsync(string projectKey, NewIssue issue, CancellationToken ct = default) => inner.CreateIssueAsync(projectKey, issue, ct);

    public IReadOnlyList<string> FeatureIssueTypes => inner.FeatureIssueTypes;

    public string? StatusFor(WorkflowStep workflowStep) => inner.StatusFor(workflowStep);

    public Task TransitionAsync(string issueKey, string status, CancellationToken ct = default) => inner.TransitionAsync(issueKey, status, ct);
  }

  [Fact]
  public async Task TickAsync_WhenTheJiraCommentFailsAfterThePullRequestOpened_ShouldFailTheRunAndKeepTheBranchAndPullRequest()
  {
    using var app = new DemoApp { ExtraServices = s => s.AddSingleton<IIssueTracker>(sp => new FailingPullRequestComments(DemoData.CreateJira(sp.GetRequiredService<TimeProvider>()))) };
    await PlanAndTickAsync(app);

    await using var db = await app.Services.GetRequiredService<IDbContextFactory<FactoryDbContext>>().CreateDbContextAsync();
    var run = await db.Runs.Include(r => r.Result).SingleAsync();
    Assert.Equal((RunStatus.Failed, FailureCategory.Infrastructure), (run.Status, run.Result!.FailureCategory!.Value));
    Assert.Equal($"factory/ACME-101-{run.Id}", run.Result.Branch);
    Assert.NotNull(run.Result.PullRequestId);
    Assert.Contains("Publishing failed: Jira is down", run.Result.Summary);
  }

  [Fact]
  public void TimeLimit_WhenTheExecutorNeedsTimeAfterTheRun_ShouldAddIt()
  {
    var executor = new BuildAgentExecutor(null!, null!, null!, null!, new BuildAgentExecutorOptions(), TimeProvider.System);

    Assert.Equal(TimeSpan.FromMinutes(45) + executor.Overhead, NightRunner.TimeLimit(new RunBudget(null, null, TimeSpan.FromMinutes(45)), executor));
    Assert.True(executor.Overhead >= new BuildAgentExecutorOptions().QueueAllowance + new BuildAgentExecutorOptions().TestTimeout);
  }

  private static async Task PlanAndTickAsync(DemoApp app)
  {
    var refinements = app.Services.GetRequiredService<RefinementService>();
    var refinement = await refinements.StartAsync("ACME-101", "dev");
    while (refinement.Step != RefinementStep.Done)
    {
      (refinement, _) = await refinements.ReplyAsync(refinement.Id, refinement.Suggestion);
    }

    await refinements.CheckAndApproveAsync(refinement.Id, "dev");
    await PlanSteps.ApprovePlanAsync(app.Services, "ACME-101");
    var planning = app.Services.GetRequiredService<RunPlanningService>();
    await planning.PlanAsync(new PlanRequest(["ACME-101"], "implement-ticket", ["v2"], FakeExecutor.ExecutorName, await planning.TonightAsync(), "dev", app.Time.GetUtcNow()));

    await app.Services.GetRequiredService<NightRunner>().TickAsync();
  }

  [Fact]
  public async Task TickAsync_WhenTheReviewTimesOut_ShouldKeepTheRunSucceededAndAuditTheFailure()
  {
    using var app = new DemoApp { ExtraServices = s => s.AddSingleton<IHunkReviewer, TimingOutReviewer>() };
    var refinements = app.Services.GetRequiredService<RefinementService>();
    var refinement = await refinements.StartAsync("ACME-101", "dev");
    while (refinement.Step != RefinementStep.Done)
    {
      (refinement, _) = await refinements.ReplyAsync(refinement.Id, refinement.Suggestion);
    }

    await refinements.CheckAndApproveAsync(refinement.Id, "dev");
    await PlanSteps.ApprovePlanAsync(app.Services, "ACME-101");
    var planning = app.Services.GetRequiredService<RunPlanningService>();
    await planning.PlanAsync(new PlanRequest(["ACME-101"], "implement-ticket", ["v2"], FakeExecutor.ExecutorName, await planning.TonightAsync(), "dev", app.Time.GetUtcNow()));

    await app.Services.GetRequiredService<NightRunner>().TickAsync();

    await using var db = await app.Services.GetRequiredService<IDbContextFactory<FactoryDbContext>>().CreateDbContextAsync();
    var run = await db.Runs.Include(r => r.Result).SingleAsync();
    Assert.Equal(RunStatus.Succeeded, run.Status);
    Assert.NotNull(run.Result!.PullRequestId);
    Assert.Contains(await app.Services.GetRequiredService<IAuditLog>().ListAsync(100), e => e.Action == "review.failed");
  }

  /// <summary>An executor whose behaviour each test chooses; registered next to the FakeExecutor.</summary>
  private sealed class ScriptedExecutor(Func<CancellationToken, Task<ExecutionResult>> run, Action<IExecutionProgress>? started = null) : IExecutor
  {
    public const string ExecutorName = "scripted";

    public string Name => ExecutorName;

    public TimeSpan Overhead => TimeSpan.Zero;

    public Task<ExecutionResult> ExecuteAsync(ContextBundle bundle, WorkspaceInfo workspace, IExecutionProgress progress, CancellationToken ct)
    {
      started?.Invoke(progress);
      return run(ct);
    }
  }

  private static ExecutionResult Result(ExecutionStatus status, string patch = "", int failed = 0) =>
    new(status, patch, new TestResults("dotnet test", 3, failed, 0, "Failed! 1 test"), new RunReport("scripted", [], []), [], ["{\"kind\":\"error\",\"text\":\"boom\"}"], TimeSpan.FromSeconds(1));

  private static async Task<Run> RunWithAsync(Func<CancellationToken, Task<ExecutionResult>> executor, Func<NightRunner, Task>? tick = null) =>
    (await RunAndTrajectoryAsync(executor, tick)).Run;

  // The trajectory is read before the demo's data folder goes.
  private static async Task<(Run Run, IReadOnlyList<string> Trajectory)> RunAndTrajectoryAsync(Func<CancellationToken, Task<ExecutionResult>> executor, Func<NightRunner, Task>? tick = null)
  {
    using var demo = new DemoHarness(new DemoApp { ExtraServices = s => s.AddSingleton<IExecutor>(new ScriptedExecutor(executor)) });
    await demo.ApproveAsync("ACME-101");
    await demo.PlanNowAsync("ACME-101", ["v2"], ScriptedExecutor.ExecutorName);

    var runner = demo.Service<NightRunner>();
    await (tick ?? (r => r.TickAsync()))(runner);

    await using var db = await demo.Service<IDbContextFactory<FactoryDbContext>>().CreateDbContextAsync();
    var run = await db.Runs.Include(r => r.Result).SingleAsync();
    return (run, demo.Service<TrajectoryStore>().ReadTail(run.Result?.TrajectoryPath).Lines);
  }

  [Fact]
  public async Task TickAsync_WhenTheExecutorThrows_ShouldFailTheRunAsInfrastructure()
  {
    var run = await RunWithAsync(_ => throw new InvalidOperationException("boom"));

    Assert.Equal((RunStatus.Failed, FailureCategory.Infrastructure, "The factory failed: boom"), (run.Status, run.Result!.FailureCategory!.Value, run.Result.Summary));
  }

  [Fact]
  public async Task TickAsync_WhenTheExecutorFails_ShouldFailTheRunWithoutVerifying()
  {
    var run = await RunWithAsync(_ => Task.FromResult(Result(ExecutionStatus.Failed)));

    Assert.Equal((RunStatus.Failed, ExecutionStatus.Failed, false), (run.Status, run.Result!.Status, run.Result.Verified));
  }

  [Fact]
  public async Task TickAsync_WhenTheExecutorsTestsFail_ShouldSayWhyAndKeepTheTestOutput()
  {
    var run = await RunWithAsync(_ => Task.FromResult(Result(ExecutionStatus.Failed, "diff", failed: 1)));

    Assert.Equal("scripted The test command `dotnet test` failed: 1 failed, 3 passed.", run.Result!.Summary);
    Assert.Equal(("dotnet test", "Failed! 1 test"), (run.Result.TestCommand, run.Result.TestOutput));
  }

  [Fact]
  public async Task TickAsync_WhenTheAgentChangedNothing_ShouldSaySo()
  {
    var run = await RunWithAsync(_ => Task.FromResult(Result(ExecutionStatus.Failed)));

    Assert.Equal("scripted The agent changed no file.", run.Result!.Summary);
  }

  [Fact]
  public async Task TickAsync_WhenTheExecutorReturnsATrajectory_ShouldStoreItForTheRunsPage()
  {
    var (_, trajectory) = await RunAndTrajectoryAsync(_ => Task.FromResult(Result(ExecutionStatus.Failed)));

    Assert.Equal(["{\"kind\":\"error\",\"text\":\"boom\"}"], trajectory);
  }

  [Fact]
  public async Task TickAsync_WhenTheExecutorStopsOnItsOwnTimeout_ShouldRecordATimeout()
  {
    var run = await RunWithAsync(_ => throw new OperationCanceledException());

    Assert.Equal((RunStatus.Failed, ExecutionStatus.TimedOut), (run.Status, run.Result!.Status));
    Assert.StartsWith("Stopped after the timeout of", run.Result.Summary);
  }

  [Fact]
  public async Task TickAsync_WhenTheFactoryShutsDownDuringARun_ShouldEndItCancelled()
  {
    using var shutdown = new CancellationTokenSource();
    var started = new TaskCompletionSource();

    var run = await RunWithAsync(
      async ct =>
      {
        started.SetResult();
        await Task.Delay(Timeout.Infinite, ct);
        throw new InvalidOperationException("not reached");
      },
      async runner =>
      {
        var tick = runner.TickAsync(shutdown.Token);
        await started.Task;
        await shutdown.CancelAsync();
        await tick;
      });

    Assert.Equal((RunStatus.Cancelled, NightRunner.Stopped), (run.Status, run.Result!.Summary));
  }

  /// <summary>The audit log, which cancels the factory's shutdown token right after the run's end is recorded.</summary>
  [Fact]
  public async Task StopAsync_WhenTheRunIsRunning_ShouldCancelItAndEndItStoppedByThePerson()
  {
    var started = new TaskCompletionSource();
    using var demo = new DemoHarness(new DemoApp
    {
      ExtraServices = s => s.AddSingleton<IExecutor>(new ScriptedExecutor(async ct =>
      {
        started.SetResult();
        await Task.Delay(Timeout.Infinite, ct);
        throw new InvalidOperationException("not reached");
      })),
    });
    await demo.ApproveAsync("ACME-101");
    await demo.PlanNowAsync("ACME-101", ["v2"], ScriptedExecutor.ExecutorName);
    var runner = demo.Service<NightRunner>();
    var tick = runner.TickAsync();
    await started.Task;
    var contexts = demo.Service<IDbContextFactory<FactoryDbContext>>();
    int id;
    await using (var db = await contexts.CreateDbContextAsync())
    {
      id = (await db.Runs.SingleAsync(r => r.Status == RunStatus.Running)).Id;
    }

    await runner.StopAsync(id, "anna");
    await tick;

    await using var check = await contexts.CreateDbContextAsync();
    var run = await check.Runs.Include(r => r.Result).SingleAsync();
    Assert.Equal((RunStatus.Cancelled, NightRunner.StoppedBy("anna"), null, "anna"), (run.Status, run.Result!.Summary, run.Result.FailureCategory, run.ReportReadBy));
    Assert.Contains(await demo.Service<IAuditLog>().ListAsync(100), e => e.Action == "run.stop" && e.Actor == "anna" && e.Target == $"run {id}");
    Assert.Null(demo.Service<RunProgress>().Of(id));
  }

  [Fact]
  public async Task StopAsync_WhenTheRunIsRunningInAnotherProcess_ShouldStoreItsEnd()
  {
    using var app = new DemoApp();
    var contexts = app.Services.GetRequiredService<IDbContextFactory<FactoryDbContext>>();
    int id;
    await using (var db = await contexts.CreateDbContextAsync())
    {
      var left = db.Runs.Add(new Run { TicketKey = "ACME-101", RunType = "implement-ticket", PromptVersion = "v2", Executor = "fake", Status = RunStatus.Running, Night = new DateOnly(2026, 11, 19) }).Entity;
      await db.SaveChangesAsync();
      id = left.Id;
    }

    await app.Services.GetRequiredService<NightRunner>().StopAsync(id, "anna");

    await using var check = await contexts.CreateDbContextAsync();
    var run = await check.Runs.Include(r => r.Result).SingleAsync();
    Assert.Equal((RunStatus.Cancelled, NightRunner.StoppedBy("anna"), "anna"), (run.Status, run.Result!.Summary, run.ReportReadBy));
  }

  private sealed class ShutdownAfterFinish(IAuditLog inner, CancellationTokenSource shutdown) : IAuditLog
  {
    public async Task RecordAsync(string actor, string action, string target, string details, CancellationToken ct = default)
    {
      await inner.RecordAsync(actor, action, target, details, ct);
      if (action == "run.finish")
      {
        await shutdown.CancelAsync();
      }
    }

    public Task<IReadOnlyList<AuditEntry>> ListAsync(int max, CancellationToken ct = default) => inner.ListAsync(max, ct);

    public Task<AuditPage> PageAsync(long? from, int pageSize, CancellationToken ct = default) => inner.PageAsync(from, pageSize, ct);
  }

  [Fact]
  public async Task TickAsync_WhenTheFactoryShutsDownRightAfterTheRunEnded_ShouldKeepItsEndAndWriteItsEvidence()
  {
    using var shutdown = new CancellationTokenSource();
    using var demo = new DemoHarness(new DemoApp
    {
      ExtraServices = s =>
      {
        s.AddSingleton<IExecutor>(new ScriptedExecutor(_ => Task.FromResult(Result(ExecutionStatus.Failed))));
        s.AddSingleton<EfAuditLog>();
        s.AddSingleton<IAuditLog>(sp => new ShutdownAfterFinish(sp.GetRequiredService<EfAuditLog>(), shutdown));
      },
    });
    await demo.ApproveAsync("ACME-101");
    await demo.PlanNowAsync("ACME-101", ["v2"], ScriptedExecutor.ExecutorName);

    await demo.Service<NightRunner>().TickAsync(shutdown.Token);

    Assert.True(shutdown.IsCancellationRequested);
    await using var db = await demo.Service<IDbContextFactory<FactoryDbContext>>().CreateDbContextAsync();
    var run = await db.Runs.Include(r => r.Result).SingleAsync();
    Assert.Equal((RunStatus.Failed, ExecutionStatus.Failed), (run.Status, run.Result!.Status));
    Assert.NotNull(run.EvidenceSha256);
  }

  [Fact]
  public async Task TickAsync_WhileTheExecutorWorks_ShouldShowItsProgressUntilTheRunEnds()
  {
    var working = new TaskCompletionSource();
    var finish = new TaskCompletionSource<ExecutionResult>();
    var executor = new ScriptedExecutor(_ => finish.Task, progress =>
    {
      progress.Phase("agent working");
      progress.Line("{\"kind\":\"tool\"}");
      progress.Tokens(1_200);
      working.SetResult();
    });
    using var demo = new DemoHarness(new DemoApp { ExtraServices = s => s.AddSingleton<IExecutor>(executor) });
    await demo.ApproveAsync("ACME-101");
    await demo.PlanNowAsync("ACME-101", ["v2"], ScriptedExecutor.ExecutorName);
    var progress = demo.Service<RunProgress>();

    var tick = demo.Service<NightRunner>().TickAsync();
    await working.Task.WaitAsync(TimeSpan.FromSeconds(30));
    await using var db = await demo.Service<IDbContextFactory<FactoryDbContext>>().CreateDbContextAsync();
    var runId = (await db.Runs.SingleAsync()).Id;
    var during = progress.Of(runId);
    finish.SetResult(Result(ExecutionStatus.Failed));
    await tick;

    Assert.Equal(("agent working", 1_200L), (during!.Phase, during.Tokens!.Value));
    Assert.Equal(["{\"kind\":\"tool\"}"], during.Trajectory);
    Assert.Null(progress.Of(runId));
  }

  [Fact]
  public async Task TickAsync_WhenThePatchDoesNotApply_ShouldFailTheRunAndSaySo()
  {
    const string patch = "diff --git a/src/Acme.Thermostat/Missing.cs b/src/Acme.Thermostat/Missing.cs\n--- a/src/Acme.Thermostat/Missing.cs\n+++ b/src/Acme.Thermostat/Missing.cs\n@@ -1,1 +1,1 @@\n-old line\n+new line\n";

    var run = await RunWithAsync(_ => Task.FromResult(Result(ExecutionStatus.Succeeded, patch)));

    Assert.Equal((RunStatus.Failed, false), (run.Status, run.Result!.Verified));
    Assert.EndsWith("The patch did not apply to a clean checkout.", run.Result.Summary);
  }

  [Fact]
  public void RunReportOf_WhenThereAreOpenQuestionsAndFailedScenarios_ShouldListThem()
  {
    var run = new Run { Id = 7, TicketKey = "ACME-101", RunType = "implement-ticket", PromptVersion = "v1", Executor = "fake", FactoryConfigCommit = "abc" };
    var result = new RunResult { Summary = "Done.", OpenQuestions = ["Which unit?"], ScenarioFailures = ["night.feature: Night mode: expected 18"], GuardFindings = ["size: 12 lines"] };

    var report = NightRunner.RunReportOf(run, result);

    Assert.Contains("- Which unit?", report);
    Assert.Contains("- Hidden scenario failed: night.feature: Night mode: expected 18", report);
    Assert.Contains("- Patch guard: size: 12 lines", report);
    Assert.DoesNotContain("- None", report);
  }

  [Fact]
  public void RunReportOf_WhenThePatchChangedFilesOutsideThePlan_ShouldNameThem()
  {
    var run = new Run { Id = 7, TicketKey = "ACME-101", RunType = "implement-ticket", PromptVersion = "v1", Executor = "fake", FactoryConfigCommit = "abc" };

    var report = NightRunner.RunReportOf(run, new RunResult { UnplannedFiles = ["a.cs", "b.cs"] });

    Assert.Contains("- Files outside the plan: 2 (`a.cs`, `b.cs`)", report);
  }

  [Fact]
  public void RunReportOf_WhenTheExecutorAskedForAModel_ShouldNameIt()
  {
    var run = new Run { Id = 7, TicketKey = "ACME-101", RunType = "implement-ticket", PromptVersion = "v1", Executor = "claude", FactoryConfigCommit = "abc" };

    Assert.Contains("- Model: claude-opus-5-5", NightRunner.RunReportOf(run, new RunResult { Model = "claude-opus-5-5" }));
  }

  [Fact]
  public void RunReportOf_WhenNoModelWasNamed_ShouldSayTheRuntimeChoseIt()
  {
    var run = new Run { Id = 7, TicketKey = "ACME-101", RunType = "implement-ticket", PromptVersion = "v1", Executor = "copilot-sdk", FactoryConfigCommit = "abc" };

    Assert.Contains($"- Model: {NightRunner.RuntimeDefaultModel}", NightRunner.RunReportOf(run, new RunResult()));
  }

  [Fact]
  public void RunReportOf_WhenThePatchStayedInsideThePlan_ShouldNotMentionIt()
  {
    var run = new Run { Id = 7, TicketKey = "ACME-101", RunType = "implement-ticket", PromptVersion = "v1", Executor = "fake", FactoryConfigCommit = "abc" };

    Assert.DoesNotContain("outside the plan", NightRunner.RunReportOf(run, new RunResult()));
  }

  [Fact]
  public void Record_WhenTheScoreIsBelowTheThreshold_ShouldStoreTheMutantsAndFlagTheRun()
  {
    // REQ-bgg8 AC5, AC6: 9 detected of 20 is 45%, below 60%; the status is not Record's to change.
    var result = new RunResult();

    NightRunner.Record(result, new MutationResult(true, 8, 10, 1, 1, "a.cs:3 Equality mutation survived"), new MutationSettings(60));

    Assert.Equal((9, 20), (result.MutantsKilled, result.MutantsCounted));
    Assert.Equal("a.cs:3 Equality mutation survived", result.MutationSummary);
    Assert.Equal("Mutation score 45% is below the run type's threshold of 60%", result.MutationFlag);
    Assert.Equal(45.0, result.MutationScore);
  }

  [Theory]
  [InlineData(60)]
  [InlineData(null)]
  public void Record_WhenTheScoreReachesTheThresholdOrThereIsNone_ShouldNotFlag(int? threshold)
  {
    var result = new RunResult();

    NightRunner.Record(result, new MutationResult(true, 3, 2, 0, 0, ""), new MutationSettings(threshold));

    Assert.Null(result.MutationFlag);
  }

  [Fact]
  public void Record_WhenMutationTestingDidNotRun_ShouldKeepTheReasonAndNotFlag()
  {
    // REQ-bgg8 AC4, AC6.
    var result = new RunResult();

    NightRunner.Record(result, MutationResult.NotRun("no source file changed"), new MutationSettings(90));

    Assert.Equal("not run: no source file changed", result.MutationSummary);
    Assert.Null(result.MutantsCounted);
    Assert.Null(result.MutationFlag);
    Assert.Null(result.MutationScore);
  }

  [Fact]
  public void RunReportOf_WhenMutationTestingRan_ShouldGiveTheScoreAndTheFlag()
  {
    var run = new Run { Id = 7, TicketKey = "ACME-101", RunType = "implement-ticket", PromptVersion = "v1", Executor = "fake", FactoryConfigCommit = "abc" };
    var result = new RunResult { MutantsKilled = 10, MutantsCounted = 12, MutationFlag = "Mutation score 83% is below the run type's threshold of 90%" };

    var report = NightRunner.RunReportOf(run, result);

    Assert.Contains("- Mutation testing: 10 of 12 mutants killed (83%)", report);
    Assert.Contains("- Mutation flag: Mutation score 83% is below the run type's threshold of 90%", report);
  }

  [Fact]
  public void RunReportOf_WhenMutationTestingDidNotRun_ShouldSayWhy()
  {
    var run = new Run { Id = 7, TicketKey = "ACME-101", RunType = "implement-ticket", PromptVersion = "v1", Executor = "fake", FactoryConfigCommit = "abc" };

    Assert.Contains("- Mutation testing: not run: no source file changed", NightRunner.RunReportOf(run, new RunResult { MutationSummary = "not run: no source file changed" }));
    Assert.DoesNotContain("Mutation", NightRunner.RunReportOf(run, new RunResult()));
  }

  [Fact]
  public void MutationLine_WhenNoMutantCounted_ShouldSaySo()
  {
    Assert.Equal("no mutant to test", NightRunner.MutationLine(new RunResult { MutantsKilled = 0, MutantsCounted = 0 }));
  }

  private static ScenarioOutcome Outcome(string scenario, bool passed, bool ran = true) => new("acme-107.feature", scenario, passed, ran ? "" : "No binding for the step: the screen shows 0 h", ran);

  private static VerificationResult FailToPass(IReadOnlyList<ScenarioOutcome> before, IReadOnlyList<ScenarioOutcome> after, bool applied = true) =>
    new(applied, new TestResults("dotnet test", 7, 0, 0, ""), after, NoMutationTesting.NotRun, before);

  private static VerificationResult PassToPass(IReadOnlyList<ScenarioOutcome> before, IReadOnlyList<ScenarioOutcome> after, int baseTestsFailed = 0, bool applied = true) =>
    new(applied, new TestResults("dotnet test", 7, 0, 0, ""), after, NoMutationTesting.NotRun, before, new TestResults("dotnet test", 7, baseTestsFailed, 0, ""));

  [Fact]
  public void PassToPassProblem_WhenEverythingPassesBeforeAndAfter_ShouldFindNone()
  {
    Assert.Null(NightRunner.PassToPassProblem(PassToPass([Outcome("weekday", true), Outcome("weekend", true)], [Outcome("weekday", true), Outcome("weekend", true)])));
  }

  [Fact]
  public void PassToPassProblem_WhenAScenarioFailsOnTheBaseCommit_ShouldBlameTheSpec()
  {
    var problem = NightRunner.PassToPassProblem(PassToPass([Outcome("weekday", false), Outcome("weekend", true)], [Outcome("weekday", true), Outcome("weekend", true)], baseTestsFailed: 1));

    Assert.Equal(FailureCategory.Spec, problem!.Value.Category);
    Assert.StartsWith("1 hidden scenarios do not pass on the base commit:", problem.Value.Reason);
  }

  [Fact]
  public void PassToPassProblem_WhenAScenarioCannotRunOnTheBaseCommit_ShouldSayWhy()
  {
    var problem = NightRunner.PassToPassProblem(PassToPass([Outcome("weekday", false, ran: false)], [Outcome("weekday", false, ran: false)]));

    Assert.Equal(FailureCategory.Spec, problem!.Value.Category);
    Assert.Contains("(1 could not run there: No binding for the step", problem.Value.Reason);
  }

  [Fact]
  public void PassToPassProblem_WhenThePatchsTestsFailOnTheBaseCommit_ShouldSayTheyDoNotPinTodaysBehaviour()
  {
    var problem = NightRunner.PassToPassProblem(PassToPass([Outcome("weekday", true)], [Outcome("weekday", true)], baseTestsFailed: 2));

    Assert.Equal(FailureCategory.Prompt, problem!.Value.Category);
    Assert.Contains("(2 failed): they do not pin today's behaviour", problem.Value.Reason);
  }

  [Fact]
  public void PassToPassProblem_WhenAScenarioPassesBeforeAndFailsAfter_ShouldSayTheBehaviourChanged()
  {
    var problem = NightRunner.PassToPassProblem(PassToPass([Outcome("weekday", true), Outcome("weekday", true)], [Outcome("weekday", true), Outcome("weekday", false)]));

    Assert.Equal(FailureCategory.Prompt, problem!.Value.Category);
    Assert.StartsWith("1 hidden scenarios pass on the base commit and fail with the patch: the refactoring changed the behaviour", problem.Value.Reason);
  }

  [Fact]
  public void PassToPassProblem_WhenTheOutcomesDoNotLineUp_ShouldCountEveryScenarioThatPassedAsBroken()
  {
    var verification = PassToPass([Outcome("weekday", true), Outcome("weekend", true)], [Outcome("weekday", true)]);

    Assert.Equal(2, verification.Broken.Count);
    Assert.Equal(FailureCategory.Prompt, NightRunner.PassToPassProblem(verification)!.Value.Category);
  }

  [Fact]
  public void PassToPassProblem_WhenThePatchDidNotApply_ShouldLeaveItToTheUsualFailure()
  {
    Assert.Null(NightRunner.PassToPassProblem(PassToPass([Outcome("weekday", false)], [], applied: false)));
  }

  [Fact]
  public void RunReportOf_WhenThePatchChangesNoTestFile_ShouldSaySoInThePassToPassLine()
  {
    var run = new Run { Id = 7, TicketKey = "ACME-105", RunType = "refactor", PromptVersion = "v1", Executor = "fake", FactoryConfigCommit = "abc" };

    var report = NightRunner.RunReportOf(run, new RunResult { BaseCommit = "def", ScenariosKept = 3 });

    Assert.Contains("- Pass-to-pass: 3 hidden scenarios passed on def and pass with the patch; the patch changes no test file", report);
  }

  [Fact]
  public void FailToPassProblem_WhenThePatchTurnsEveryReproducingScenarioGreen_ShouldFindNone()
  {
    var verification = FailToPass([Outcome("empty week", false), Outcome("recorded days", true)], [Outcome("empty week", true), Outcome("recorded days", true)]);

    Assert.Null(NightRunner.FailToPassProblem(verification));
    Assert.Single(verification.Reproducing);
  }

  [Fact]
  public void FailToPassProblem_WhenTheOnlyFailureOnTheBaseCommitCouldNotRun_ShouldNotCountItAsReproduced()
  {
    var verification = FailToPass([Outcome("empty week", false, ran: false), Outcome("recorded days", true)], [Outcome("empty week", false, ran: false), Outcome("recorded days", true)]);

    var problem = NightRunner.FailToPassProblem(verification);

    Assert.Empty(verification.Reproducing);
    Assert.Equal(FailureCategory.Spec, problem!.Value.Category);
    Assert.Contains("(1 could not run there: No binding for the step: the screen shows 0 h)", problem.Value.Reason);
    Assert.Contains("the bug is not reproduced", problem.Value.Reason);
  }

  [Fact]
  public void FailToPassProblem_WhenAReproducingScenarioCannotRunWithThePatch_ShouldSayTheBugIsNotFixed()
  {
    var problem = NightRunner.FailToPassProblem(FailToPass([Outcome("empty week", false)], [Outcome("empty week", false, ran: false)]));

    Assert.Equal(FailureCategory.Prompt, problem!.Value.Category);
  }

  [Fact]
  public void FailToPassProblem_WhenTwoScenariosShareATitle_ShouldPairThemByPosition()
  {
    // A person may give two scenarios the same title; the passing one must not hide the failing one.
    var problem = NightRunner.FailToPassProblem(
      FailToPass([Outcome("empty history", false), Outcome("empty history", false)], [Outcome("empty history", true), Outcome("empty history", false)]));

    Assert.StartsWith("1 of 2 reproducing hidden scenarios still fail", problem!.Value.Reason);
  }

  [Fact]
  public void StillFailing_WhenTheOutcomesDoNotLineUp_ShouldCountEveryReproducingScenario()
  {
    var verification = FailToPass([Outcome("empty week", false), Outcome("empty month", false)], [Outcome("empty week", true)]);

    Assert.Equal(2, verification.StillFailing.Count);
  }

  [Fact]
  public void FailToPassProblem_WhenNoScenarioFailsOnTheBaseCommit_ShouldBlameTheSpec()
  {
    var problem = NightRunner.FailToPassProblem(FailToPass([Outcome("recorded days", true)], [Outcome("recorded days", true)]));

    Assert.Equal(FailureCategory.Spec, problem!.Value.Category);
    Assert.Contains("the bug is not reproduced", problem.Value.Reason);
  }

  [Fact]
  public void FailToPassProblem_WhenAReproducingScenarioStillFails_ShouldSayTheBugIsNotFixed()
  {
    var problem = NightRunner.FailToPassProblem(
      FailToPass([Outcome("empty week", false), Outcome("empty month", false)], [Outcome("empty week", true), Outcome("empty month", false)]));

    Assert.Equal(FailureCategory.Prompt, problem!.Value.Category);
    Assert.StartsWith("1 of 2 reproducing hidden scenarios still fail", problem.Value.Reason);
  }

  [Fact]
  public void FailToPassProblem_WhenThePatchDidNotApply_ShouldLeaveItToTheUsualFailure()
  {
    Assert.Null(NightRunner.FailToPassProblem(FailToPass([Outcome("empty week", false)], [], applied: false)));
  }

  [Fact]
  public void NothingRanProblem_WhenNoHiddenScenarioRan_ShouldFailForMissingTests()
  {
    // REQ-qj87 AC11: unbound steps must not read as a success.
    var problem = NightRunner.NothingRanProblem(1, FailToPass([], [Outcome("weekday", false, ran: false)]));

    Assert.Equal(FailureCategory.MissingTests, problem?.Category);
    Assert.StartsWith("No hidden scenario ran with the patch (No binding for the step", problem?.Reason, StringComparison.Ordinal);
  }

  [Fact]
  public void NothingRanProblem_WhenOneScenarioRan_ShouldFindNone() =>
    Assert.Null(NightRunner.NothingRanProblem(1, FailToPass([], [Outcome("weekday", false, ran: false), Outcome("weekend", true)])));

  [Fact]
  public void NothingRanProblem_WhenTheRunHasNoHiddenScenarios_ShouldFindNone() =>
    Assert.Null(NightRunner.NothingRanProblem(0, FailToPass([], [])));

  [Fact]
  public void FailToPassProblem_WhenAScenarioNeedsTheSeamOnTheBaseAndPassesAfter_ShouldCountItAsReproduced()
  {
    // REQ-qj87 AC6: missing seam code on the base commit is the bug's failing state, as at the check.
    var seam = new ScenarioOutcome("acme-107.feature", "weekday", false, "needs the code seam: TheHistoryIsEmpty", Ran: false, NeedsSeam: true);
    var verification = FailToPass([seam], [Outcome("weekday", true)]);

    Assert.Equal((1, 0), (verification.Reproducing.Count, verification.NotRunOnBase.Count));
    Assert.Null(NightRunner.FailToPassProblem(verification));
  }

  [Fact]
  public void AfterPatch_WhenAScenarioStillNeedsTheSeam_ShouldSayThePatchDoesNotProvideIt()
  {
    // REQ-qj87 AC22: after the patch the seam should exist; the run report says the patch is missing it.
    var seam = new ScenarioOutcome("boost.feature", "Boost", false, ScenarioOutcome.NeedsTheSeam + "CurrentThermostat; CS1061: x", Ran: false, NeedsSeam: true);

    Assert.Equal("the patch does not provide the code seam: CurrentThermostat; CS1061: x", seam.AfterPatch);
    Assert.Equal("failed", (seam with { NeedsSeam = false, Message = "failed" }).AfterPatch);
  }

  [Fact]
  public void ScenarioFailures_WhenTheSeamIsMissingAndThePatchChangedTheStepFolder_ShouldNameThoseFiles()
  {
    // REQ-qj87 AC23: as in THERMOSTATDEMO-45, the missing member may be in a file verification put back.
    var seam = new ScenarioOutcome("boost.feature", "Boost", false, ScenarioOutcome.NeedsTheSeam + "CurrentThermostat; CS1061: x", Ran: false, NeedsSeam: true);
    var patch = NightTestData.Diff("tests/Acme.Thermostat.Tests/Steps/ThermostatSteps.cs", ["public Thermostat CurrentThermostat => _thermostat;"]) + NightTestData.Diff("src/Acme.Thermostat/Thermostat.cs", ["// boost"]);

    var failure = Assert.Single(NightRunner.ScenarioFailures([seam], patch, ["tests/Acme.Thermostat.Tests/Steps/"]));

    Assert.Equal(
      "boost.feature: Boost: the patch does not provide the code seam: CurrentThermostat; CS1061: x (the patch changed tests/Acme.Thermostat.Tests/Steps/ThermostatSteps.cs, which verification puts back to the base commit)",
      failure);
  }

  [Fact]
  public void ScenarioFailures_WhenNoScenarioNeedsTheSeam_ShouldNotMentionTheStepFolder()
  {
    // REQ-qj87 AC23: the agent's own bindings in the step folder are normal; they explain only a missing seam.
    var patch = NightTestData.Diff("tests/Acme.Thermostat.Tests/Steps/BoostSteps.cs", ["// mine"]);

    var failures = NightRunner.ScenarioFailures([Outcome("weekday", false), Outcome("weekend", true)], patch, ["tests/Acme.Thermostat.Tests/Steps/"]);

    Assert.DoesNotContain("verification puts back", Assert.Single(failures), StringComparison.Ordinal);
  }
}
