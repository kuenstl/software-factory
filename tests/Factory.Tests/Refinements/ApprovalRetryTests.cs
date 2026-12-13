using Factory.Connectors.Fakes;
using Factory.Core.Domain;
using Factory.Core.Ports;
using Factory.Tests.Support;
using Factory.Web.Hosting;
using Microsoft.Extensions.DependencyInjection;

namespace Factory.Tests.Refinements;

/// <summary>REQ-002 business rule: an approval that failed half-way continues on the next try without writing twice.</summary>
public sealed class ApprovalRetryTests
{
  /// <summary>The demo Jira, except that the first spec comment fails.</summary>
  private sealed class FailFirstComment(IIssueTracker inner) : IIssueTracker
  {
    public int Failures { get; private set; }

    public Task<IReadOnlyList<Issue>> ListIssuesAsync(string projectKey, CancellationToken ct = default) => inner.ListIssuesAsync(projectKey, ct);

    public Task<Issue?> GetIssueAsync(string key, CancellationToken ct = default) => inner.GetIssueAsync(key, ct);

    public Task<IssueComment> AddCommentAsync(string issueKey, string body, CancellationToken ct = default) =>
      Failures++ == 0 ? throw new InvalidOperationException("Jira is down") : inner.AddCommentAsync(issueKey, body, ct);

    public Task<Issue> CreateSubTaskAsync(string parentKey, string summary, string description, CancellationToken ct = default) => inner.CreateSubTaskAsync(parentKey, summary, description, ct);

    public Task<Issue> CreateIssueAsync(string projectKey, NewIssue issue, CancellationToken ct = default) => inner.CreateIssueAsync(projectKey, issue, ct);

    public IReadOnlyList<string> FeatureIssueTypes => inner.FeatureIssueTypes;

    public string? StatusFor(WorkflowStep step) => inner.StatusFor(step);

    public Task TransitionAsync(string issueKey, string status, CancellationToken ct = default) => inner.TransitionAsync(issueKey, status, ct);
  }

  // A new feature, so the approval writes the issue before the comment fails: an approval that wrote to the tracker
  // (REQ-002 business rule). For a ticket the comment is the only write since ADR-d6mj.
  private static async Task<(DemoApp App, RefinementService Service, Refinement Draft)> DraftAsync(bool newFeature = true)
  {
    var app = new DemoApp { ExtraServices = s => s.AddSingleton<IIssueTracker>(sp => new FailFirstComment(DemoData.CreateJira(sp.GetRequiredService<TimeProvider>()))) };
    var service = app.Services.GetRequiredService<RefinementService>();
    var refinement = newFeature ? await service.StartNewFeatureAsync("Frost protection", "dev") : await service.StartAsync("ACME-101", "dev");
    while (refinement.Step != RefinementStep.Done)
    {
      (refinement, _) = await service.ReplyAsync(refinement.Id, refinement.Suggestion);
    }

    // Approval needs a check against today's code (ADR-k99k); a new feature's hidden scenarios are written once its issue exists.
    if (!newFeature)
    {
      refinement = await service.CheckScenariosAsync(refinement.Id, "dev");
    }
    return (app, service, refinement);
  }

  [Fact]
  public async Task ApproveAsync_WhenRetriedAfterTheCommentFailed_ShouldCommentOnceAndCreateNoSubTask()
  {
    var (app, service, draft) = await DraftAsync(newFeature: false);
    using var _ = app;
    var jira = app.Services.GetRequiredService<IIssueTracker>();
    var before = (await jira.ListIssuesAsync("ACME")).Count;
    var comments = (await jira.GetIssueAsync("ACME-101"))!.Comments.Count;

    await Assert.ThrowsAsync<InvalidOperationException>(() => service.ApproveAsync(draft.Id, "dev"));
    var approved = await service.ApproveAsync(draft.Id, "dev");

    Assert.Equal(RefinementState.Approved, approved.State);
    // Sub-tasks follow with the plan (REQ-034 AC16, ADR-d6mj).
    Assert.Equal(before, (await jira.ListIssuesAsync("ACME")).Count);
    Assert.All(approved.SubTasks, t => Assert.Null(t.JiraKey));
    Assert.Equal(comments + 1, (await jira.GetIssueAsync("ACME-101"))!.Comments.Count);
  }

  [Fact]
  public async Task UpdateDraftAsync_WhenAnApprovalAlreadyWroteToJira_ShouldRefuse()
  {
    var (app, service, draft) = await DraftAsync();
    using var _ = app;
    await Assert.ThrowsAsync<InvalidOperationException>(() => service.ApproveAsync(draft.Id, "dev"));

    var refused = await Assert.ThrowsAsync<RefinementRefusedException>(() => service.UpdateDraftAsync(draft.Id, "changed", draft.SubTasks));

    Assert.Contains("approve again", refused.Message);
  }

  [Fact]
  public async Task ResolveOpenQuestionAsync_WhenAnApprovalAlreadyWroteToJira_ShouldRefuse()
  {
    var (app, service, draft) = await DraftAsync();
    using var _ = app;
    await Assert.ThrowsAsync<InvalidOperationException>(() => service.ApproveAsync(draft.Id, "dev"));

    var refused = await Assert.ThrowsAsync<RefinementRefusedException>(() => service.ResolveOpenQuestionAsync(draft.Id, 0, "No"));

    Assert.Contains("approve again", refused.Message);
  }

  [Fact]
  public async Task ApproveAsync_WhenClickedTwiceAtOnce_ShouldApproveOnceAndRefuseTheOther()
  {
    var (app, service, draft) = await DraftAsync();
    using var _ = app;
    await Assert.ThrowsAsync<InvalidOperationException>(() => service.ApproveAsync(draft.Id, "dev")); // uses up the failure
    var jira = app.Services.GetRequiredService<IIssueTracker>();
    var subTasksBefore = (await jira.ListIssuesAsync("ACME")).Count;

    var both = await Task.WhenAll(Try(() => service.ApproveAsync(draft.Id, "dev")), Try(() => service.ApproveAsync(draft.Id, "dev")));

    Assert.Equal(1, both.Count(ok => ok));
    Assert.Equal(subTasksBefore, (await jira.ListIssuesAsync("ACME")).Count);
  }

  private static async Task<bool> Try(Func<Task> action)
  {
    try
    {
      await action();
      return true;
    }
    catch (RefinementRefusedException)
    {
      return false;
    }
  }
}
