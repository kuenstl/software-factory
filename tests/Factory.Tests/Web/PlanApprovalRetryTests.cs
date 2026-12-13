using Factory.Connectors.Fakes;
using Factory.Core.Domain;
using Factory.Core.Ports;
using Factory.Tests.Support;
using Factory.Web.Hosting;
using Microsoft.Extensions.DependencyInjection;

namespace Factory.Tests.Web;

/// <summary>
/// REQ-034 AC16 (ADR-d6mj): a plan's approval writes its sub-issues one by one and saves each key, so an approval
/// that failed half-way is finished by approving again without writing twice; until then the plan cannot change.
/// </summary>
public sealed class PlanApprovalRetryTests : IDisposable
{
  /// <summary>The demo Jira, except that the second sub-task fails once.</summary>
  private sealed class FailSecondSubTask(IIssueTracker inner) : IIssueTracker
  {
    private int _subTasks;

    public Task<IReadOnlyList<Issue>> ListIssuesAsync(string projectKey, CancellationToken ct = default) => inner.ListIssuesAsync(projectKey, ct);

    public Task<Issue?> GetIssueAsync(string key, CancellationToken ct = default) => inner.GetIssueAsync(key, ct);

    public Task<IssueComment> AddCommentAsync(string issueKey, string body, CancellationToken ct = default) => inner.AddCommentAsync(issueKey, body, ct);

    public Task<Issue> CreateSubTaskAsync(string parentKey, string summary, string description, CancellationToken ct = default) =>
      ++_subTasks == 2 ? throw new InvalidOperationException("Jira is down") : inner.CreateSubTaskAsync(parentKey, summary, description, ct);

    public Task<Issue> CreateIssueAsync(string projectKey, NewIssue issue, CancellationToken ct = default) => inner.CreateIssueAsync(projectKey, issue, ct);

    public IReadOnlyList<string> FeatureIssueTypes => inner.FeatureIssueTypes;

    public string? StatusFor(WorkflowStep step) => inner.StatusFor(step);

    public Task TransitionAsync(string issueKey, string status, CancellationToken ct = default) => inner.TransitionAsync(issueKey, status, ct);
  }

  private readonly DemoHarness _demo = new(new DemoApp
  {
    ExtraServices = s => s.AddSingleton<IIssueTracker>(sp => new FailSecondSubTask(DemoData.CreateJira(sp.GetRequiredService<TimeProvider>()))),
  });

  public void Dispose() => _demo.Dispose();

  private PlanningService Service => _demo.Service<PlanningService>();

  private async Task<int> SubTasksAsync() => (await _demo.Service<IIssueTracker>().ListIssuesAsync("ACME")).Count(i => i.ParentKey == "ACME-101");

  private async Task<ImplementationPlan> HalfApprovedAsync()
  {
    await _demo.ApproveSpecAsync("ACME-101");
    var plan = await Service.WriteAsync("ACME-101", DemoHarness.User);
    await Assert.ThrowsAsync<InvalidOperationException>(() => Service.ApproveAsync(plan.Id, DemoHarness.User));
    return plan;
  }

  [Fact]
  public async Task ApproveAsync_WhenRetriedAfterASubTaskFailed_ShouldWriteOnlyTheRest()
  {
    var plan = await HalfApprovedAsync();
    Assert.Equal(1, await SubTasksAsync());

    var approved = await Service.ApproveAsync(plan.Id, DemoHarness.User);

    Assert.Equal(PlanState.Approved, approved.State);
    Assert.Equal(2, await SubTasksAsync());
    Assert.All(approved.SubIssues, s => Assert.NotNull(s.Key));
    Assert.Equal(2, approved.SubIssues.Select(s => s.Key).Distinct().Count());
  }

  [Fact]
  public async Task UpdateAsync_WhenAnApprovalAlreadyWroteASubTask_ShouldRefuse()
  {
    var plan = await HalfApprovedAsync();

    var refused = await Assert.ThrowsAsync<PlanRefusedException>(() =>
      Service.UpdateAsync(plan.Id, new PlanEdit(plan.Tasks, "changed", plan.Rollback, plan.OutOfScope, []), DemoHarness.User));

    Assert.Contains("approve again", refused.Message);
  }

  [Fact]
  public async Task WriteAsync_WhenWrittenAgainAfterAnApprovalWroteASubTask_ShouldRefuse()
  {
    await HalfApprovedAsync();

    var refused = await Assert.ThrowsAsync<PlanRefusedException>(() => Service.WriteAsync("ACME-101", DemoHarness.User, again: true));

    Assert.Contains("approve again", refused.Message);
  }

  [Fact]
  public async Task SetRunTypeAsync_WhenAnApprovalAlreadyWroteASubTask_ShouldRefuse()
  {
    var plan = await HalfApprovedAsync();

    await Assert.ThrowsAsync<PlanRefusedException>(() => Service.SetRunTypeAsync(plan.Id, "implement-ticket", DemoHarness.User));
  }
}
