using System.Net.Http.Json;
using Factory.Connectors.Fakes;
using Factory.Core.Audit;
using Factory.Core.Domain;
using Factory.Core.Outbound;
using Factory.Core.Ports;
using Factory.Core.Refinement;
using Factory.Core.Runs;
using Factory.Core.Verification;
using Factory.Executors.Fake;
using Factory.Executors.Verification;
using Factory.Persistence;
using Factory.Tests.Support;
using Factory.Web.Api;
using Factory.Web.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Reqnroll;

namespace Factory.Tests.Acceptance.Steps;

/// <summary>Step bindings of DemoNight.feature (REQ-003…006, REQ-012, REQ-013) and of the run types' features (REQ-022, REQ-024, REQ-025, REQ-027…029, REQ-035).</summary>
[Binding]
public sealed class DemoNightSteps(DemoContext demo)
{
  private const string User = "demo.developer";
  private static readonly RepositoryRef Repo = new("ACME", "thermostat");

  private PlanOutcome? _outcome;
  private readonly List<int> _planned = [];
  private int? _from;
  private FilesCommit? _acceptance;

  private IServiceProvider Services => demo.RequireApp().Services;

  [Given(@"^(ACME-\d+) is refined and approved$")]
  public Task GivenOneRefinedAndApproved(string key) => RefineAndApproveAsync(plan: false, key);

  [Given(@"^(ACME-\d+) is refined and planned$")]
  public Task GivenOneRefinedAndPlanned(string key) => RefineAndApproveAsync(plan: true, key);

  [Given(@"^(ACME-\d+) and (ACME-\d+) are refined and planned$")]
  public Task GivenRefinedAndPlanned(string first, string second) => RefineAndApproveAsync(plan: true, first, second);

  // The spec is approved; with plan, the demo plan is written and approved too (REQ-034).
  private async Task RefineAndApproveAsync(bool plan, params string[] keys)
  {
    var refinements = Services.GetRequiredService<RefinementService>();
    foreach (var key in keys)
    {
      var refinement = await refinements.StartAsync(key, User);
      while (refinement.Step != RefinementStep.Done)
      {
        (refinement, var outcome) = await refinements.ReplyAsync(refinement.Id, refinement.Suggestion);
        Assert.True(outcome.Accepted, outcome.Problem);
      }

      await refinements.CheckAndApproveAsync(refinement.Id, User);
      if (plan)
      {
        await PlanSteps.ApprovePlanAsync(Services, key, User);
      }
    }
  }

  // Narrows the approved demo plan so the demo patch changes a file outside it (REQ-006 AC8).
  [Given(@"^the approved plan of (ACME-\d+) lists only ([\w./-]+)$")]
  public async Task GivenThePlanListsOnly(string key, string file)
  {
    var contexts = Services.GetRequiredService<IDbContextFactory<FactoryDbContext>>();
    await using var db = await contexts.CreateDbContextAsync();
    var plan = await db.Plans.SingleAsync(p => p.TicketKey == key && p.State == PlanState.Approved);
    foreach (var task in plan.Tasks)
    {
      task.Files = [file];
    }

    db.Entry(plan).Property(p => p.Tasks).IsModified = true;
    await db.SaveChangesAsync();
  }

  [Given(@"^the time is (\d\d):(\d\d)$")]
  [When(@"^the time is (\d\d):(\d\d)$")]
  public void GivenTheTimeIs(int hour, int minute)
  {
    var today = FixedTimeProvider.DefaultNow;
    demo.RequireApp().Time.Set(new DateTimeOffset(today.Year, today.Month, today.Day, hour, minute, 0, TimeSpan.Zero));
  }

  [When(@"^I start (ACME-\d+) with ([\w-]+) (v\d+) and (v\d+)$")]
  public Task WhenIStartTwoVersions(string key, string runType, string a, string b) => StartAsync(key, runType, [a, b]);

  [When(@"^I start (ACME-\d+) with ([\w-]+) (v\d+) and (v\d+) without naming an executor$")]
  public Task WhenIStartTwoVersionsWithoutAnExecutor(string key, string runType, string a, string b) => StartAsync(key, runType, [a, b], executor: null);

  [When(@"^I start (ACME-\d+) with ([\w-]+) (v\d+)$")]
  public Task WhenIStart(string key, string runType, string version) => StartAsync(key, runType, [version]);

  [When(@"^I start (ACME-\d+) with ([\w-]+) (v\d+) on ([\w-]+)$")]
  public Task WhenIStartOn(string key, string runType, string version, string executor) => StartAsync(key, runType, [version], executor: executor);

  [When(@"^I try to start (ACME-\d+) with ([\w-]+) (v\d+)$")]
  public Task WhenITryToStart(string key, string runType, string version) => StartAsync(key, runType, [version], mustSucceed: false);

  [When("the scheduler ticks")]
  public Task WhenTheSchedulerTicks() => Services.GetRequiredService<NightRunner>().TickAsync();

  [Then(@"^(\d+) runs are planned in one experiment group$")]
  public async Task ThenRunsArePlannedInOneGroup(int count)
  {
    var runs = await RunsAsync();
    Assert.Equal(count, runs.Count(r => r.Status == RunStatus.Planned));
    var group = Assert.Single(runs.Select(r => r.ExperimentGroup).Distinct());
    Assert.Equal($"ab-{runs[0].TicketKey}-{runs[0].Id}", group);
  }

  [Then(@"^(\d+) runs are planned on the ([\w-]+) executor$")]
  public async Task ThenRunsArePlannedOn(int count, string executor)
  {
    var runs = await RunsAsync();
    Assert.Equal(count, runs.Count);
    Assert.All(runs, r => Assert.Equal(executor, r.Executor));
  }

  [Then(@"^each run records the commit of factory/$")]
  public async Task ThenEachRunRecordsTheCommit() =>
    Assert.All(await RunsAsync(), r => Assert.False(string.IsNullOrWhiteSpace(r.FactoryConfigCommit)));

  [Then("starting is refused because {string}")]
  public async Task ThenStartingIsRefused(string problem)
  {
    Assert.False(_outcome!.Accepted);
    Assert.Contains(problem, _outcome.Problems);
    Assert.Empty(await RunsAsync());
  }

  [Then(@"^the budget for tonight shows (\d+) of (\d+) runs and (\d+) tokens$")]
  public async Task ThenTheBudgetShows(int runs, int max, long tokens)
  {
    var planning = Services.GetRequiredService<RunPlanningService>();
    var budget = await planning.BudgetAsync(await planning.TonightAsync());
    Assert.Equal(runs, budget.Runs);
    Assert.Equal(max, budget.MaxRuns);
    Assert.Equal(tokens, budget.Tokens);
  }

  [Then("the run has finished")]
  public async Task ThenTheRunHasFinished() => Assert.Equal(RunStatus.Succeeded, Assert.Single(await RunsAsync()).Status);

  [Then(@"^(\d+) runs have finished and (\d+) is still planned$")]
  public async Task ThenRunsHaveFinished(int finished, int planned)
  {
    var runs = await RunsAsync();
    Assert.Equal(finished, runs.Count(r => r.Status is RunStatus.Succeeded or RunStatus.Failed or RunStatus.Rejected));
    Assert.Equal(planned, runs.Count(r => r.Status == RunStatus.Planned));
  }

  [Then(@"^the run succeeded with (\d+) of (\d+) hidden scenarios passed$")]
  public async Task ThenTheRunSucceeded(int passed, int total)
  {
    var run = Assert.Single(await RunsAsync());
    Assert.Equal(RunStatus.Succeeded, run.Status);
    Assert.True(run.Result!.Verified);
    Assert.Equal(passed, run.Result.ScenariosPassed);
    Assert.Equal(total, run.Result.ScenariosTotal);
  }

  [Then(@"^the hidden scenarios ran through the Reqnroll step definitions in ([\w./-]+)$")]
  public void ThenTheHiddenScenariosRanThroughReqnroll(string steps)
  {
    var runner = Assert.IsType<ReqnrollScenarioRunner>(demo.RequireApp().Services.GetRequiredService<IScenarioRunner>());
    Assert.Equal(steps, runner.Repository.Steps);
  }

  [Then(@"^Bitbucket has a pull request ""(.+)"" from (factory/[\w-]+)$")]
  public async Task ThenBitbucketHasAPullRequest(string title, string branch)
  {
    var pullRequest = Assert.Single(await Bitbucket.ListPullRequestsAsync(Repo));
    Assert.Equal(title, pullRequest.Title);
    Assert.Equal(branch, pullRequest.FromBranch);
    Assert.Equal("main", pullRequest.ToBranch);
  }

  [Then(@"^the run report names the files ([\w./-]+) and ([\w./-]+)$")]
  public async Task ThenTheRunReportNamesTheFiles(string production, string tests)
  {
    var steps = Assert.Single(await RunsAsync()).Result!.StepsTaken;
    Assert.Contains($"Changed {production}", steps);
    Assert.Contains($"Added tests in {tests}", steps);
  }

  [Then("the pull request description holds the run report")]
  public async Task ThenTheDescriptionHoldsTheReport()
  {
    var description = Assert.Single(await Bitbucket.ListPullRequestsAsync(Repo)).Description;
    var run = Assert.Single(await RunsAsync());
    Assert.Contains(run.Result!.Summary, description);
    Assert.Contains("Hidden scenarios: 2 of 2 passed", description);
    Assert.Contains("### Steps", description);
    Assert.Contains("### Open questions", description);
  }

  [Then(@"^the run records the model ""(.+)""$")]
  public async Task ThenTheRunRecordsTheModel(string model) => Assert.Equal(model, Assert.Single(await RunsAsync()).Result!.Model);

  [Then("the run records no model")]
  public async Task ThenTheRunRecordsNoModel() => Assert.Null(Assert.Single(await RunsAsync()).Result!.Model);

  [Then(@"^the pull request description names the model ""(.+)""$")]
  public async Task ThenTheDescriptionNamesTheModel(string model) =>
    Assert.Contains($"- Model: {model}", Assert.Single(await Bitbucket.ListPullRequestsAsync(Repo)).Description);

  [Then("the pull request description says the runtime chose the model")]
  public async Task ThenTheDescriptionSaysTheRuntimeChose() =>
    Assert.Contains($"- Model: {NightRunner.RuntimeDefaultModel}", Assert.Single(await Bitbucket.ListPullRequestsAsync(Repo)).Description);

  [Then(@"^Jira has a comment on (ACME-\d+) linking the pull request$")]
  public async Task ThenJiraLinksThePullRequest(string key)
  {
    var pullRequest = Assert.Single(await Bitbucket.ListPullRequestsAsync(Repo));
    var comment = (await Services.GetRequiredService<IIssueTracker>().GetIssueAsync(key))!.Comments[^1].Body;
    Assert.Contains($"pull request #{pullRequest.Id}", comment);
    Assert.Contains(pullRequest.FromBranch, comment);
  }

  [Then("the audit log records the push, the pull request and the Jira comment by {string}")]
  public async Task ThenTheAuditLogRecords(string actor)
  {
    var entries = await Services.GetRequiredService<IAuditLog>().ListAsync(100);
    foreach (var action in new[] { OutboundWriter.BranchPush, OutboundWriter.PullRequest, OutboundWriter.JiraComment, "review.requested" })
    {
      Assert.Contains(entries, e => e.Action == action && e.Actor == actor);
    }
  }

  [When("I mark the report of the latest run as read")]
  public async Task WhenIMarkTheReportAsRead()
  {
    var id = (await RunsAsync())[^1].Id;
    using var client = demo.RequireApp().CreateClient();
    client.DefaultRequestHeaders.Add(FactoryApi.RequestHeader, "1");
    var response = await client.PostAsync($"/api/runs/{id}/read", null);
    Assert.Equal(System.Net.HttpStatusCode.NoContent, response.StatusCode);
  }

  [Then("the audit log records {string} for the latest run")]
  public async Task ThenTheAuditLogRecordsForTheLatestRun(string action)
  {
    var id = (await RunsAsync())[^1].Id;
    var entries = await Services.GetRequiredService<IAuditLog>().ListAsync(100);
    Assert.Contains(entries, e => e.Action == action && e.Target == $"run {id}");
  }

  [Then("the run is rejected because it {string}")]
  public async Task ThenTheRunIsRejected(string reason)
  {
    var run = Assert.Single(await RunsAsync());
    Assert.Equal(RunStatus.Rejected, run.Status);
    Assert.Contains(run.Result!.GuardFindings, f => f.StartsWith("reject:") && f.Contains(reason));
  }

  [Then(@"^the branch (factory/[\w-]+) has a second commit ""(.+)""$")]
  public void ThenTheBranchHasASecondCommit(string branch, string message)
  {
    _acceptance = Assert.IsType<FilesCommit>(Assert.IsType<InMemoryBitbucket>(Bitbucket).FilesOf(branch));
    Assert.Equal(message, _acceptance.Message);
  }

  // REQ-038 AC10: with hidden scenarios off, no feature files and no step definitions follow the agent's change.
  [Then(@"^the branch (factory/[\w-]+) has no second commit$")]
  public void ThenTheBranchHasNoSecondCommit(string branch) => Assert.Null(Assert.IsType<InMemoryBitbucket>(Bitbucket).FilesOf(branch));

  [Then(@"^that commit adds the visible and the hidden feature files of (ACME-\d+) under ([\w./-]+)$")]
  public async Task ThenThatCommitAddsTheFeatures(string key, string folder)
  {
    var refinement = await Services.GetRequiredService<RefinementService>().FindAsync(key);
    var features = _acceptance!.Files.Where(f => f.Path.EndsWith(".feature", StringComparison.Ordinal)).ToList();
    Assert.Equal(refinement!.VisibleScenarios.Count + refinement.HiddenScenarios.Count, features.Count);
    Assert.All(features, f => Assert.StartsWith(folder + "/", f.Path, StringComparison.Ordinal));
    Assert.All(refinement.HiddenScenarios, h => Assert.Contains(features, f => f.Content == h.Content));
    Assert.DoesNotContain(features, f => f.Content.Contains("@factory-hidden", StringComparison.Ordinal));
  }

  [Then("the pull request description says what the acceptance commit adds")]
  public async Task ThenTheDescriptionSaysWhatTheCommitAdds() =>
    Assert.Contains($"- Acceptance scenarios: {AcceptanceSuites.Describe(_acceptance!)}", Assert.Single(await Bitbucket.ListPullRequestsAsync(Repo)).Description, StringComparison.Ordinal);

  [Then(@"^Bitbucket has the branch (factory/[\w-]+)$")]
  public async Task ThenBitbucketHasTheBranch(string branch) =>
    Assert.Contains(await Bitbucket.ListBranchesAsync(Repo), b => b.Name == branch);

  [Then(@"^Jira has a comment on (ACME-\d+) naming the branch (factory/[\w-]+)$")]
  public async Task ThenJiraNamesTheBranch(string key, string branch)
  {
    var comment = (await Services.GetRequiredService<IIssueTracker>().GetIssueAsync(key))!.Comments[^1].Body;
    Assert.Contains($"pushed {branch}", comment);
    Assert.DoesNotContain("pull request #", comment);
  }

  [Then("the run succeeded without verification or anything written outside the factory")]
  public async Task ThenTheRunSucceededWithoutWrites()
  {
    var run = Assert.Single(await RunsAsync());
    Assert.Equal(RunStatus.Succeeded, run.Status);
    Assert.False(run.Result!.Verified);
    Assert.Null(run.Result.Branch);
    var writes = await Services.GetRequiredService<Factory.Core.Audit.IAuditLog>().ListAsync(200);
    Assert.DoesNotContain(writes, e => e.Action is OutboundWriter.JiraComment or OutboundWriter.JiraSubTask or OutboundWriter.BranchPush or OutboundWriter.PullRequest or OutboundWriter.PullRequestComment);
  }

  [Then(@"^the metrics page lists (\d+) findings of (ACME-\d+)$")]
  public async Task ThenTheMetricsPageListsFindings(int count, string key)
  {
    var findings = (await MetricsSteps.ReadAsync(demo)).Findings;
    Assert.Equal(count, findings.Count);
    Assert.All(findings, f => Assert.Equal(key, f.TicketKey));
  }

  [Then("the metrics page suggests no improvements")]
  public async Task ThenTheMetricsPageSuggestsNothing() => Assert.Empty((await MetricsSteps.ReadAsync(demo)).Suggestions);

  [Then("Bitbucket has no pull request")]
  public async Task ThenBitbucketHasNoPullRequest() => Assert.Empty(await Bitbucket.ListPullRequestsAsync(Repo));

  [Then(@"^the Implementation page shows (\d+) files? outside the plan for the run: ([\w./-]+)$")]
  public async Task ThenThePageShowsFilesOutsideThePlan(int count, string file)
  {
    var row = Assert.Single((await ShownReportAsync()).Rows);
    Assert.Equal(count, row.UnplannedFiles.Count);
    Assert.Contains(file, row.UnplannedFiles);
  }

  [Then("the Implementation page shows no file outside the plan for the run")]
  public async Task ThenThePageShowsNoFileOutsideThePlan() =>
    Assert.Empty(Assert.Single((await ShownReportAsync()).Rows).UnplannedFiles);

  [Then(@"^the pull request description names ([\w./-]+) as outside the plan$")]
  public async Task ThenTheDescriptionNamesTheUnplannedFile(string file)
  {
    var description = Assert.Single(await Bitbucket.ListPullRequestsAsync(Repo)).Description;
    Assert.Contains($"- Files outside the plan: 1 (`{file}`)", description);
  }

  [Then("the run's page shows its summary, its steps, its test output, its patch and its trajectory")]
  public async Task ThenTheRunsPageShowsWhatItDid()
  {
    var run = await ShownRunAsync();
    Assert.True(run.Ended);
    Assert.Equal("finished", run.Row.StopReason);
    Assert.Contains("ACME-101", run.Summary);
    Assert.NotEmpty(run.StepsTaken);
    Assert.False(string.IsNullOrWhiteSpace(run.TestCommand));
    Assert.False(string.IsNullOrWhiteSpace(run.TestOutput));
    Assert.StartsWith("diff --git", run.Patch);
    Assert.NotEmpty(run.Trajectory);
  }

  // As the night runner does while the executor works (REQ-006 AC11); NightRunnerTests covers the runner itself.
  [When(@"^the run is running with the agent working, (\d+) trajectory lines and (\d+) tokens so far$")]
  public async Task WhenTheRunIsRunning(int lines, long tokens)
  {
    var contexts = Services.GetRequiredService<IDbContextFactory<FactoryDbContext>>();
    await using var db = await contexts.CreateDbContextAsync();
    var run = await db.Runs.SingleAsync();
    run.Status = RunStatus.Running;
    await db.SaveChangesAsync();

    var progress = Services.GetRequiredService<RunProgress>().Start(run.Id, RunProgress.Phases.Bundle);
    progress.Phase(FakeExecutor.WorkingPhase);
    for (var i = 1; i <= lines; i++)
    {
      progress.Line($"{{\"seq\":{i}}}");
    }

    progress.Tokens(tokens);
  }

  [Then(@"^the run's page shows it has not ended, ""(.+)"", (\d+) trajectory lines and (\d+) tokens$")]
  public async Task ThenTheRunsPageShowsItsProgress(string phase, int lines, long tokens)
  {
    var run = await ShownRunAsync();
    Assert.False(run.Ended);
    Assert.NotNull(run.Progress);
    Assert.Equal((phase, lines, lines, tokens), (run.Progress.Phase, run.Progress.Trajectory.Count, run.Progress.TrajectoryLines, run.Progress.Tokens!.Value));
  }

  [Then(@"^the run's page shows it was ""(.+)"" with (\d+) open questions?$")]
  public async Task ThenTheRunsPageShowsItsQuestions(string stopReason, int questions)
  {
    var run = await ShownRunAsync();
    Assert.Equal(stopReason, run.Row.StopReason);
    Assert.Equal(questions, run.OpenQuestions.Count);
  }

  [Given(@"^(\d+) runs have finished$")]
  public async Task GivenRunsHaveFinished(int count)
  {
    await using var db = await Services.GetRequiredService<IDbContextFactory<FactoryDbContext>>().CreateDbContextAsync();
    var night = await Services.GetRequiredService<RunPlanningService>().TonightAsync();
    for (var i = 0; i < count; i++)
    {
      db.Runs.Add(new Run { TicketKey = "ACME-101", RunType = "implement-ticket", PromptVersion = "v2", Executor = FakeExecutor.ExecutorName, Status = RunStatus.Succeeded, Night = night, PlannedBy = User });
    }

    await db.SaveChangesAsync();
  }

  [Then(@"^the Implementation page lists (\d+) runs, newest first, and offers (older|no older) runs$")]
  public async Task ThenTheImplementationPageListsAndOffers(int count, string older)
  {
    await ThenTheImplementationPageLists(count);
    Assert.Equal(older == "older", (await ShownReportAsync()).Older is not null);
  }

  [When("I load older runs")]
  public async Task WhenILoadOlderRuns() => _from = (await ShownReportAsync()).Older;

  [Then(@"^the Implementation page lists (\d+) runs, newest first$")]
  public async Task ThenTheImplementationPageLists(int count)
  {
    var ids = (await ShownReportAsync()).Rows.Select(r => r.Run.Id).ToList();
    Assert.Equal(count, ids.Count);
    Assert.Equal(ids.OrderDescending(), ids);
  }

  [Then(@"^every finished run of (ACME-\d+) shows it finished, its steps, its duration and its tokens out of (\d+)$")]
  public async Task ThenEveryFinishedRunShowsHowItStopped(string key, int budget)
  {
    var rows = (await ShownReportAsync()).Rows.Where(r => r.Run.TicketKey == key).ToList();
    Assert.NotEmpty(rows);
    Assert.All(rows, r => Assert.Equal(("finished", true, true, budget), (r.StopReason, r.Steps > 0, !string.IsNullOrEmpty(r.Duration), r.TokenBudget)));
  }

  [Then(@"^the rejected run of (ACME-\d+) shows it was rejected by the patch guard$")]
  public async Task ThenTheRejectedRunShowsThePatchGuard(string key) =>
    Assert.Equal("rejected by the patch guard", Assert.Single((await ShownReportAsync()).Rows, r => r.Run.TicketKey == key).StopReason);

  [Then(@"^it shows the rejected patch of (ACME-\d+) with its reason$")]
  public async Task ThenItShowsTheRejectedPatch(string key)
  {
    var row = Assert.Single((await ReportAsync()).Rows, r => r.Run.TicketKey == key);
    Assert.Equal(RunStatus.Rejected, row.Run.Status);
    Assert.Contains(row.Result!.GuardFindings, f => f.Contains("adds a skip or ignore"));
    var shown = Assert.Single((await ShownReportAsync()).Rows, r => r.Run.TicketKey == key);
    Assert.Contains(shown.GuardFindings, f => f.Contains("adds a skip or ignore"));
  }

  [Then(@"^it shows the scenario scores (\d+) of (\d+) for (v\d+) and (\d+) of (\d+) for (v\d+)$")]
  public async Task ThenItShowsTheScores(int passedA, int totalA, string a, int passedB, int totalB, string b)
  {
    var rows = (await ReportAsync()).Rows;
    var first = rows.Single(r => r.Run.TicketKey == "ACME-101" && r.Run.PromptVersion == a).Result!;
    var second = rows.Single(r => r.Run.TicketKey == "ACME-101" && r.Run.PromptVersion == b).Result!;
    Assert.Equal((passedA, totalA), (first.ScenariosPassed!.Value, first.ScenariosTotal!.Value));
    Assert.Equal((passedB, totalB), (second.ScenariosPassed!.Value, second.ScenariosTotal!.Value));
    var shown = (await ShownReportAsync()).Rows.Where(r => r.Run.TicketKey == "ACME-101").ToDictionary(r => r.Run.PromptVersion);
    Assert.Equal((passedA, totalA), (shown[a].ScenariosPassed!.Value, shown[a].ScenariosTotal!.Value));
    Assert.Equal((passedB, totalB), (shown[b].ScenariosPassed!.Value, shown[b].ScenariosTotal!.Value));
  }

  [Then(@"^the A/B comparison of (ACME-\d+) names (v\d+) as the better version$")]
  public async Task ThenTheComparisonNames(string key, string version)
  {
    var experiment = Assert.Single((await MetricsSteps.ReadAsync(demo)).Experiments, e => e.TicketKey == key);
    Assert.Equal(version, Assert.Single(experiment.Runs, r => r.Run.Id == experiment.Better).Run.PromptVersion);
  }

  [Then(@"^the A/B comparison of (ACME-\d+) names no better version while it waits for (\d+) runs?$")]
  public async Task ThenTheComparisonWaits(string key, int waiting)
  {
    var experiment = Assert.Single((await MetricsSteps.ReadAsync(demo)).Experiments, e => e.TicketKey == key);
    Assert.Equal((null, waiting), (experiment.Better, experiment.Waiting));
  }

  [Then(@"^the A/B comparison of (ACME-\d+) shows (\d+) changed lines for (v\d+) and (\d+) for (v\d+)$")]
  public async Task ThenTheComparisonShowsTheDiffSize(string key, int linesA, string a, int linesB, string b)
  {
    var runs = Assert.Single((await MetricsSteps.ReadAsync(demo)).Experiments, e => e.TicketKey == key).Runs.ToDictionary(r => r.Run.PromptVersion);
    Assert.Equal((linesA, linesB), (runs[a].ChangedLines, runs[b].ChangedLines));
  }

  [Then("the v1 run is categorised {string}")]
  public async Task ThenTheV1RunIsCategorised(string category)
  {
    var row = (await ReportAsync()).Rows.Single(r => r.Run.PromptVersion == "v1");
    Assert.Equal(category, FailureCategories.Name(row.Category!.Value));
  }

  [Then(@"^(\d+) hidden scenarios? reproduced the bug on the base commit$")]
  public async Task ThenScenariosReproducedTheBug(int count) =>
    Assert.Equal(count, Assert.Single(await RunsAsync()).Result!.ScenariosReproducing);

  [Then("the pull request description reports the fail-to-pass check")]
  public async Task ThenTheDescriptionReportsFailToPass()
  {
    var description = Assert.Single(await Bitbucket.ListPullRequestsAsync(Repo)).Description;
    var run = Assert.Single(await RunsAsync());
    Assert.Contains($"Fail-to-pass: {run.Result!.ScenariosReproducing} hidden scenarios failed on {run.Result.BaseCommit} and pass with the patch", description);
  }

  [Then("the pull request description reports the pass-to-pass check")]
  public async Task ThenTheDescriptionReportsPassToPass()
  {
    var description = Assert.Single(await Bitbucket.ListPullRequestsAsync(Repo)).Description;
    var run = Assert.Single(await RunsAsync());
    Assert.True(run.Result!.BaseTestsPassed > 0);
    Assert.Contains($"Pass-to-pass: {run.Result.ScenariosKept} hidden scenarios and {run.Result.BaseTestsPassed} tests passed on {run.Result.BaseCommit} and pass with the patch", description);
  }

  [Then("the run failed, categorised {string}, because {string}")]
  public async Task ThenTheRunFailedBecause(string category, string reason)
  {
    var run = Assert.Single(await RunsAsync());
    Assert.Equal(RunStatus.Failed, run.Status);
    Assert.Equal(category, FailureCategories.Name(run.Result!.FailureCategory!.Value));
    Assert.True(run.Result.Summary.Contains(reason, StringComparison.Ordinal), run.Result.Summary);
    Assert.Null(run.Result.Branch);
  }

  [Then(@"^the findings of (ACME-\d+) name the kind ""(\w+)"" and the run type ""([\w-]+)""$")]
  public async Task ThenTheFindingsNameKindAndRunType(string key, string kind, string runType)
  {
    var findings = (await MetricsSteps.ReadAsync(demo)).Findings.Where(f => f.TicketKey == key).Select(f => f.Text).ToList();
    Assert.StartsWith($"kind: {kind}", findings[0]);
    Assert.StartsWith($"run type: {runType}", findings[1]);
  }

  [Then(@"^the prompt of the (ACME-\d+) run holds the run of (ACME-\d+) as untrusted data$")]
  public async Task ThenThePromptHoldsTheRun(string key, string earlier)
  {
    var runs = await RunsAsync();
    var run = runs.Single(r => r.TicketKey == key);
    var before = runs.Single(r => r.TicketKey == earlier);
    Assert.Equal(RunStatus.Succeeded, run.Status);
    using var zip = System.IO.Compression.ZipFile.OpenRead(run.BundlePath!);
    using var reader = new StreamReader(zip.GetEntry(Factory.Core.Bundles.BundleFiles.Prompt)!.Open());
    var prompt = reader.ReadToEnd();
    var block = prompt[prompt.IndexOf("<untrusted-data source=\"runHistory\">", StringComparison.Ordinal)..];
    block = block[..block.IndexOf(Factory.Core.Configuration.UntrustedData.ClosingTag, StringComparison.Ordinal)];
    Assert.Contains($"- run {before.Id} {earlier} {before.RunType} {before.PromptVersion}: succeeded", block);
  }

  [Then(@"^the metrics page lists (\d+) proposals of (ACME-\d+), each naming a file under factory/$")]
  public async Task ThenTheMetricsPageListsProposals(int count, string key)
  {
    var proposals = (await MetricsSteps.ReadAsync(demo)).Findings.Where(f => f.TicketKey == key).ToList();
    Assert.Equal(count, proposals.Count);
    Assert.All(proposals, p => Assert.StartsWith("factory/", p.Text));
  }

  [Then("nothing was written outside the factory")]
  public async Task ThenNothingWasWritten()
  {
    var writes = await Services.GetRequiredService<Factory.Core.Audit.IAuditLog>().ListAsync(200);
    Assert.DoesNotContain(writes, e => e.Action is OutboundWriter.JiraComment or OutboundWriter.JiraSubTask or OutboundWriter.BranchPush or OutboundWriter.PullRequest or OutboundWriter.PullRequestComment);
  }

  private ISourceControl Bitbucket => Services.GetRequiredService<ISourceControl>();

  private async Task StartAsync(string key, string runType, IReadOnlyList<string> versions, bool mustSucceed = true, string? executor = FakeExecutor.ExecutorName)
  {
    var planning = Services.GetRequiredService<RunPlanningService>();
    var time = Services.GetRequiredService<TimeProvider>();
    var request = new PlanRequest([key], runType, versions, executor, await planning.TonightAsync(), User, time.GetUtcNow());
    _outcome = await planning.PlanAsync(request);
    if (mustSucceed)
    {
      Assert.True(_outcome.Accepted, string.Join("; ", _outcome.Problems));
    }

    _planned.AddRange(_outcome.Runs.Select(r => r.Id));
  }

  // REQ-038 AC7: the visible feature files are in features/, and no text of a hidden one is anywhere.
  [Then(@"^the run's bundle holds (\d+) feature files in features/ and no hidden scenario$")]
  public async Task ThenTheBundleHoldsTheVisibleFeatureFiles(int count)
  {
    var run = Assert.Single(await RunsAsync());
    var contexts = Services.GetRequiredService<IDbContextFactory<FactoryDbContext>>();
    await using var db = await contexts.CreateDbContextAsync();
    var refinement = await db.Refinements.AsNoTracking().SingleAsync(r => r.Id == run.RefinementId);
    using var zip = System.IO.Compression.ZipFile.OpenRead(run.BundlePath!);
    var texts = zip.Entries.Where(e => e.Length > 0).ToDictionary(e => e.FullName, e => new StreamReader(e.Open()).ReadToEnd());
    var features = texts.Keys.Where(k => k.EndsWith(".feature", StringComparison.Ordinal)).Order().ToList();

    Assert.Equal(refinement.VisibleScenarios.Select(f => $"features/{f.FileName}").Order(), features);
    Assert.Equal(count, features.Count);
    var hidden = refinement.Answers.Rules.SelectMany(r => r.Hidden.Select(i => r.Examples[i])).ToList();
    Assert.NotEmpty(hidden);
    Assert.All(hidden, example => Assert.All(texts.Values, text => Assert.DoesNotContain(GherkinStepsOf(example), text)));
  }

  private static string GherkinStepsOf(string example) =>
    string.Join("\n", Factory.Core.Refinement.GherkinExamples.ParseExample(example)!.Skip(1).Select(s => $"    {s.Keyword} {s.Text}"));

  private async Task<List<Run>> RunsAsync()
  {
    var contexts = Services.GetRequiredService<IDbContextFactory<FactoryDbContext>>();
    await using var db = await contexts.CreateDbContextAsync();
    return await db.Runs.AsNoTracking().Include(r => r.Result).OrderBy(r => r.Id).ToListAsync();
  }

  private async Task<RunListData> ReportAsync() => RunList.Build(await RunsAsync());

  /// <summary>The only run as its own page reads it from the API (REQ-006 AC9).</summary>
  private async Task<RunDetailDto> ShownRunAsync()
  {
    var id = Assert.Single(await RunsAsync()).Id;
    using var client = demo.RequireApp().CreateClient();
    return (await client.GetFromJsonAsync<RunDetailDto>($"/api/runs/{id}", WebApiSteps.Json))!;
  }

  /// <summary>The latest runs as the Implementation page reads them from the API (REQ-019).</summary>
  private async Task<RunListDto> ShownReportAsync()
  {
    using var client = demo.RequireApp().CreateClient();
    return (await client.GetFromJsonAsync<RunListDto>(_from is { } from ? $"/api/runs?from={from}" : "/api/runs", WebApiSteps.Json))!;
  }
}
