using Factory.Connectors.Fakes;
using Factory.Core.Audit;
using Factory.Core.Bundles;
using Factory.Core.Ports;
using Factory.Executors.TeamCity;
using Factory.Core.Domain;
using Factory.Core.Review;
using Factory.Core.Runs;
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
    var executor = new TeamCityExecutor(null!, null!, null!, null!, new TeamCityExecutorOptions(), TimeProvider.System);

    Assert.Equal(TimeSpan.FromMinutes(45) + executor.Overhead, NightRunner.TimeLimit(new RunBudget(null, null, TimeSpan.FromMinutes(45)), executor));
    Assert.True(executor.Overhead >= new TeamCityExecutorOptions().QueueAllowance + new TeamCityExecutorOptions().TestTimeout);
  }

  private static async Task PlanAndTickAsync(DemoApp app)
  {
    var refinements = app.Services.GetRequiredService<RefinementService>();
    var refinement = await refinements.StartAsync("ACME-101", "dev");
    while (refinement.Step != RefinementStep.Done)
    {
      (refinement, _) = await refinements.ReplyAsync(refinement.Id, refinement.Suggestion);
    }

    await refinements.ApproveAsync(refinement.Id, "dev");
    var planning = app.Services.GetRequiredService<RunPlanningService>();
    await planning.PlanAsync(new PlanRequest(["ACME-101"], "implement-ticket", ["v2"], FakeExecutor.ExecutorName, true, await planning.TonightAsync(), "dev", app.Time.GetUtcNow()));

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

    await refinements.ApproveAsync(refinement.Id, "dev");
    var planning = app.Services.GetRequiredService<RunPlanningService>();
    await planning.PlanAsync(new PlanRequest(["ACME-101"], "implement-ticket", ["v2"], FakeExecutor.ExecutorName, true, await planning.TonightAsync(), "dev", app.Time.GetUtcNow()));

    await app.Services.GetRequiredService<NightRunner>().TickAsync();

    await using var db = await app.Services.GetRequiredService<IDbContextFactory<FactoryDbContext>>().CreateDbContextAsync();
    var run = await db.Runs.Include(r => r.Result).SingleAsync();
    Assert.Equal(RunStatus.Succeeded, run.Status);
    Assert.NotNull(run.Result!.PullRequestId);
    Assert.Contains(await app.Services.GetRequiredService<IAuditLog>().ListAsync(100), e => e.Action == "review.failed");
  }
}
