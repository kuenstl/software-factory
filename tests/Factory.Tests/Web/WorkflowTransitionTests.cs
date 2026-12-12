using Factory.Connectors.Fakes;
using Factory.Core.Audit;
using Factory.Core.Domain;
using Factory.Core.Ports;
using Factory.Core.Runs;
using Factory.Executors.Fake;
using Factory.Tests.Support;
using Factory.Web.Hosting;
using Microsoft.Extensions.DependencyInjection;

namespace Factory.Tests.Web;

/// <summary>REQ-jby9 AC6: the factory moves a ticket in the team's workflow, audited, without ever failing the work.</summary>
public sealed class WorkflowTransitionTests
{
  private static readonly Dictionary<WorkflowStep, string> Statuses = new()
  {
    [WorkflowStep.SpecApproved] = "Selected for Development",
    [WorkflowStep.RunStarted] = "In Progress",
    [WorkflowStep.PullRequestOpened] = "In Review",
  };

  /// <summary>The demo Jira, except that no transition is allowed.</summary>
  private sealed class NoTransitions(IIssueTracker inner) : IIssueTracker
  {
    public Task<IReadOnlyList<Issue>> ListIssuesAsync(string projectKey, CancellationToken ct = default) => inner.ListIssuesAsync(projectKey, ct);

    public Task<Issue?> GetIssueAsync(string key, CancellationToken ct = default) => inner.GetIssueAsync(key, ct);

    public Task<IssueComment> AddCommentAsync(string issueKey, string body, CancellationToken ct = default) => inner.AddCommentAsync(issueKey, body, ct);

    public Task<Issue> CreateSubTaskAsync(string parentKey, string summary, string description, CancellationToken ct = default) => inner.CreateSubTaskAsync(parentKey, summary, description, ct);

    public Task<Issue> CreateIssueAsync(string projectKey, NewIssue issue, CancellationToken ct = default) => inner.CreateIssueAsync(projectKey, issue, ct);

    public IReadOnlyList<string> FeatureIssueTypes => inner.FeatureIssueTypes;

    public string? StatusFor(WorkflowStep step) => inner.StatusFor(step);

    public Task TransitionAsync(string issueKey, string status, CancellationToken ct = default) =>
      throw new InvalidOperationException($"{issueKey} has no transition from 'To Do' to '{status}'");
  }

  private static DemoApp App(Func<IIssueTracker, IIssueTracker>? wrap = null, bool statuses = true) => new()
  {
    ExtraServices = s => s.AddSingleton<IIssueTracker>(sp =>
    {
      var jira = new InMemoryJira(sp.GetRequiredService<TimeProvider>(), DemoData.Issues, statuses: statuses ? Statuses : null);
      return wrap is null ? jira : wrap(jira);
    }),
  };

  private static async Task<Refinement> ApproveAsync(DemoApp app)
  {
    var refinements = app.Services.GetRequiredService<RefinementService>();
    var refinement = await refinements.StartAsync("ACME-101", "dev");
    while (refinement.Step != RefinementStep.Done)
    {
      (refinement, _) = await refinements.ReplyAsync(refinement.Id, refinement.Suggestion);
    }

    return await refinements.CheckAndApproveAsync(refinement.Id, "dev");
  }

  private static async Task RunAsync(DemoApp app, string version = "v2")
  {
    await ApproveAsync(app);
    await PlanSteps.ApprovePlanAsync(app.Services, "ACME-101");
    var planning = app.Services.GetRequiredService<RunPlanningService>();
    await planning.PlanAsync(new PlanRequest(["ACME-101"], "implement-ticket", [version], FakeExecutor.ExecutorName, await planning.TonightAsync(), "dev", app.Time.GetUtcNow()));
    await app.Services.GetRequiredService<NightRunner>().TickAsync();
  }

  private static async Task<List<AuditEntry>> TransitionsAsync(DemoApp app) =>
    (await app.Services.GetRequiredService<IAuditLog>().ListAsync(500)).Where(e => e.Action.StartsWith("jira.transition", StringComparison.Ordinal)).OrderBy(e => e.Id).ToList();

  [Fact]
  public async Task ApproveAsync_WhenTheSpecApprovedStepHasAStatus_ShouldMoveTheTicketThereAndAuditIt()
  {
    using var app = App();

    await ApproveAsync(app);

    Assert.Equal("Selected for Development", (await app.Services.GetRequiredService<IIssueTracker>().GetIssueAsync("ACME-101"))!.Status);
    var entry = Assert.Single(await TransitionsAsync(app));
    Assert.Equal(("dev", "jira.transition", "ACME-101", "SpecApproved: moved to Selected for Development"), (entry.Actor, entry.Action, entry.Target, entry.Details));
  }

  [Fact]
  public async Task TickAsync_WhenARunOpensAPullRequest_ShouldMoveTheTicketToInProgressThenInReview()
  {
    using var app = App();

    await RunAsync(app);

    Assert.Equal("In Review", (await app.Services.GetRequiredService<IIssueTracker>().GetIssueAsync("ACME-101"))!.Status);
    Assert.Equal(
      ["SpecApproved: moved to Selected for Development", "RunStarted: moved to In Progress", "PullRequestOpened: moved to In Review"],
      (await TransitionsAsync(app)).Select(e => e.Details));
  }

  [Fact]
  public async Task TickAsync_WhenNoStepHasAStatus_ShouldMoveNothingAndAuditNothing()
  {
    using var app = App(statuses: false);

    await RunAsync(app);

    Assert.Equal("To Do", (await app.Services.GetRequiredService<IIssueTracker>().GetIssueAsync("ACME-101"))!.Status);
    Assert.Empty(await TransitionsAsync(app));
  }

  [Fact]
  public async Task ApproveAsync_WhenTheMoveFails_ShouldStillApproveAndAuditTheFailure()
  {
    using var app = App(jira => new NoTransitions(jira));

    var approved = await ApproveAsync(app);

    Assert.Equal(RefinementState.Approved, approved.State);
    var entry = Assert.Single(await TransitionsAsync(app));
    Assert.Equal(("jira.transition.failed", "ACME-101 has no transition from 'To Do' to 'Selected for Development'"), (entry.Action, entry.Details));
  }

  [Fact]
  public async Task TickAsync_WhenAReviewFixRuns_ShouldLeaveTheTicketWhereItIs()
  {
    using var app = App();
    await RunAsync(app, "v1");
    var reviews = app.Services.GetRequiredService<ReviewService>();
    var entry = Assert.Single(await reviews.LoadBoardAsync());
    Assert.NotEmpty(entry.Findings);
    foreach (var finding in entry.Findings)
    {
      await reviews.DecideAsync(finding.Id, accept: true, "dev");
    }

    using var client = app.CreateClient();
    using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/review/pull-requests/{entry.PullRequest.Id}/fix");
    request.Headers.Add(Factory.Web.Api.FactoryApi.RequestHeader, "1");
    using var response = await client.SendAsync(request);
    response.EnsureSuccessStatusCode();
    await app.Services.GetRequiredService<NightRunner>().TickAsync();

    await using var db = await app.Services.GetRequiredService<Microsoft.EntityFrameworkCore.IDbContextFactory<Factory.Persistence.FactoryDbContext>>().CreateDbContextAsync();
    Assert.Equal(RunStatus.Succeeded, db.Runs.Single(r => r.FixOfRunId != null).Status);
    Assert.Equal("In Review", (await app.Services.GetRequiredService<IIssueTracker>().GetIssueAsync("ACME-101"))!.Status);
    Assert.Equal(3, (await TransitionsAsync(app)).Count);
  }

  [Fact]
  public async Task TickAsync_WhenTheMovesFail_ShouldStillFinishTheRun()
  {
    using var app = App(jira => new NoTransitions(jira));

    await RunAsync(app);

    await using var db = await app.Services.GetRequiredService<Microsoft.EntityFrameworkCore.IDbContextFactory<Factory.Persistence.FactoryDbContext>>().CreateDbContextAsync();
    Assert.Equal(RunStatus.Succeeded, Assert.Single(db.Runs).Status);
    Assert.Equal(3, (await TransitionsAsync(app)).Count(e => e.Action == "jira.transition.failed"));
  }
}
