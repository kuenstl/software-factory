using Factory.Connectors.Fakes;
using Factory.Core.Domain;
using Factory.Core.Ports;
using Factory.Core.Refinement;
using Factory.Tests.Support;
using Factory.Web.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Factory.Tests.Web;

/// <summary>REQ-037: context and new features in the refinement service.</summary>
public sealed class RefinementContextServiceTests : IDisposable
{
  private readonly DemoHarness _app = new();

  public void Dispose() => _app.Dispose();

  private RefinementService Service => _app.Service<RefinementService>();

  private static async Task<Refinement> DraftAsync(RefinementService service, Refinement refinement)
  {
    while (refinement.Step != RefinementStep.Done)
    {
      (refinement, _) = await service.ReplyAsync(refinement.Id, refinement.Suggestion);
    }

    return refinement;
  }

  /// <summary>The demo Jira, except that the first spec comment fails.</summary>
  private sealed class FailFirstComment(IIssueTracker inner) : IIssueTracker
  {
    private int _failures;

    public Task<IReadOnlyList<Issue>> ListIssuesAsync(string projectKey, CancellationToken ct = default) => inner.ListIssuesAsync(projectKey, ct);

    public Task<Issue?> GetIssueAsync(string key, CancellationToken ct = default) => inner.GetIssueAsync(key, ct);

    public Task<IssueComment> AddCommentAsync(string issueKey, string body, CancellationToken ct = default) =>
      _failures++ == 0 ? throw new InvalidOperationException("Jira is down") : inner.AddCommentAsync(issueKey, body, ct);

    public Task<Issue> CreateSubTaskAsync(string parentKey, string summary, string description, CancellationToken ct = default) => inner.CreateSubTaskAsync(parentKey, summary, description, ct);

    public Task<Issue> CreateIssueAsync(string projectKey, string summary, string description, CancellationToken ct = default) => inner.CreateIssueAsync(projectKey, summary, description, ct);
  }

  [Fact]
  public async Task ApproveAsync_WhenANewFeatureIsRetriedAfterTheCommentFailed_ShouldCreateTheIssueOnce()
  {
    using var app = new DemoApp { ExtraServices = s => s.AddSingleton<IIssueTracker>(sp => new FailFirstComment(DemoData.CreateJira(sp.GetRequiredService<TimeProvider>()))) };
    var service = app.Services.GetRequiredService<RefinementService>();
    var jira = app.Services.GetRequiredService<IIssueTracker>();
    var before = (await jira.ListIssuesAsync("ACME")).Count;
    var draft = await DraftAsync(service, await service.StartNewFeatureAsync("Frost protection", "", "dev"));

    await Assert.ThrowsAsync<InvalidOperationException>(() => service.ApproveAsync(draft.Id, "dev"));
    var approved = await service.ApproveAsync(draft.Id, "dev");

    Assert.Equal(RefinementState.Approved, approved.State);
    Assert.Equal(before + 1 + draft.SubTasks.Count, (await jira.ListIssuesAsync("ACME")).Count);
    var issue = Assert.Single(await jira.ListIssuesAsync("ACME"), i => i.Summary == "Frost protection" && i.ParentKey is null);
    // REQ-038: the feature files, the spec and the sub-tasks take the new key.
    var prefix = $"{issue.Key.ToLowerInvariant()}-";
    Assert.All(approved.VisibleScenarios, f => Assert.StartsWith(prefix, f.FileName));
    Assert.Contains($"features/{prefix}", approved.Spec);
    Assert.DoesNotContain("features/new-", approved.Spec);
    Assert.All(approved.SubTasks, t => Assert.DoesNotContain("features/new-", t.Description));
  }

  [Fact]
  public async Task StartNewFeatureAsync_WhenTheSummaryIsEmpty_ShouldRefuse()
  {
    var refused = await Assert.ThrowsAsync<RefinementRefusedException>(() => Service.StartNewFeatureAsync(" ", "", DemoHarness.User));

    Assert.Contains("summary", refused.Message);
  }

  [Fact]
  public async Task StartNewFeatureAsync_WhenStarted_ShouldProposeTheDescriptionAsTheIdea()
  {
    var refinement = await Service.StartNewFeatureAsync("Frost protection", "Keep pipes from freezing.", DemoHarness.User);

    Assert.Equal(("", true, "Keep pipes from freezing."), (refinement.TicketKey, refinement.NewFeature, refinement.Suggestion));
    Assert.Contains("new feature \"Frost protection\"", refinement.Messages[0].Text);
  }

  [Fact]
  public async Task ListNewFeaturesAsync_WhenOneIsApproved_ShouldListOnlyTheOthers()
  {
    var open = await Service.StartNewFeatureAsync("Open feature", "", DemoHarness.User);
    var done = await DraftAsync(Service, await Service.StartNewFeatureAsync("Done feature", "", DemoHarness.User));
    await Service.ApproveAsync(done.Id, DemoHarness.User);

    var listed = await Service.ListNewFeaturesAsync();

    Assert.Equal([open.Id], listed.Select(r => r.Id));
  }

  [Fact]
  public async Task FindAsync_WhenAskedForAnEmptyKey_ShouldNotFindANewFeature()
  {
    await Service.StartNewFeatureAsync("Frost protection", "", DemoHarness.User);

    Assert.Null(await Service.FindAsync(""));
  }

  [Fact]
  public async Task AddJiraContextAsync_WhenTheDraftIsReady_ShouldAddItWithoutAskingAgain()
  {
    var draft = await DraftAsync(Service, await Service.StartAsync("ACME-101", DemoHarness.User));

    var refinement = await Service.AddJiraContextAsync(draft.Id, "acme-103", DemoHarness.User);

    Assert.Equal("ACME-103", Assert.Single(refinement.Context).Reference);
    Assert.Equal(draft.Messages.Count, refinement.Messages.Count);
  }

  [Fact]
  public async Task AddJiraContextAsync_WhenTheKeyIsNotAKey_ShouldRefuse()
  {
    var refinement = await Service.StartAsync("ACME-101", DemoHarness.User);

    var refused = await Assert.ThrowsAsync<RefinementRefusedException>(() => Service.AddJiraContextAsync(refinement.Id, "night mode", DemoHarness.User));

    Assert.Contains("not a Jira key", refused.Message);
  }

  [Fact]
  public async Task AddGitHubContextAsync_WhenGitHubIsNotConfigured_ShouldRefuseAndSayWhy()
  {
    using var app = new DemoApp { ExtraServices = s => s.RemoveAll<IGitHubIssues>() };
    var service = app.Services.GetRequiredService<RefinementService>();
    var refinement = await service.StartAsync("ACME-101", "dev");

    var refused = await Assert.ThrowsAsync<RefinementRefusedException>(() => service.AddGitHubContextAsync(refinement.Id, "acme/thermostat-app#12", "dev"));

    Assert.Contains("GitHub is not configured", refused.Message);
  }

  [Fact]
  public async Task AddGitHubContextAsync_WhenTheIssueDoesNotExist_ShouldRefuse()
  {
    var refinement = await Service.StartAsync("ACME-101", DemoHarness.User);

    var refused = await Assert.ThrowsAsync<RefinementRefusedException>(() => Service.AddGitHubContextAsync(refinement.Id, "acme/thermostat-app#99", DemoHarness.User));

    Assert.Contains("does not exist on GitHub", refused.Message);
  }

  [Fact]
  public async Task AddGitHubContextAsync_WhenOnlyANumberIsGiven_ShouldReadItFromTheConfiguredRepository()
  {
    var refinement = await Service.StartAsync("ACME-101", DemoHarness.User);

    var refused = await Assert.ThrowsAsync<RefinementRefusedException>(() => Service.AddGitHubContextAsync(refinement.Id, "#12", DemoHarness.User));

    // The demo repository is ACME/thermostat, which has no GitHub issues: the number was looked up there.
    Assert.Contains("thermostat#12 does not exist", refused.Message);
  }

  [Fact]
  public async Task RemoveContextAsync_WhenTheRefinementIsApproved_ShouldRefuse()
  {
    var draft = await DraftAsync(Service, await Service.StartAsync("ACME-101", DemoHarness.User));
    await Service.AddJiraContextAsync(draft.Id, "ACME-103", DemoHarness.User);
    await Service.ApproveAsync(draft.Id, DemoHarness.User);

    await Assert.ThrowsAsync<RefinementRefusedException>(() => Service.RemoveContextAsync(draft.Id, ContextKind.JiraIssue, "ACME-103", DemoHarness.User));
    await Assert.ThrowsAsync<RefinementRefusedException>(() => Service.AddJiraContextAsync(draft.Id, "ACME-102", DemoHarness.User));
  }

  [Fact]
  public async Task RemoveContextAsync_WhenTheItemIsNotThere_ShouldThrowNotFound()
  {
    var refinement = await Service.StartAsync("ACME-101", DemoHarness.User);

    await Assert.ThrowsAsync<KeyNotFoundException>(() => Service.RemoveContextAsync(refinement.Id, ContextKind.File, "x.md", DemoHarness.User));
  }

  [Fact]
  public async Task UpdateDraftAsync_WhenTheNewFeaturesIssueWasCreated_ShouldRefuse()
  {
    var draft = await DraftAsync(Service, await Service.StartNewFeatureAsync("Frost protection", "", DemoHarness.User));
    await Service.ApproveAsync(draft.Id, DemoHarness.User);

    await Assert.ThrowsAsync<RefinementRefusedException>(() => Service.UpdateDraftAsync(draft.Id, "x", draft.SubTasks));
  }

  /// <summary>The demo Jira, except that reading an issue fails as a real Jira does for a project the token cannot see.</summary>
  private sealed class ForbiddenIssues(IIssueTracker inner, string forbidden) : IIssueTracker
  {
    public Task<IReadOnlyList<Issue>> ListIssuesAsync(string projectKey, CancellationToken ct = default) => inner.ListIssuesAsync(projectKey, ct);

    public Task<Issue?> GetIssueAsync(string key, CancellationToken ct = default) =>
      key == forbidden ? throw new ConnectorException("Jira", System.Net.HttpStatusCode.Forbidden, "GET failed with 403") : inner.GetIssueAsync(key, ct);

    public Task<IssueComment> AddCommentAsync(string issueKey, string body, CancellationToken ct = default) => inner.AddCommentAsync(issueKey, body, ct);

    public Task<Issue> CreateSubTaskAsync(string parentKey, string summary, string description, CancellationToken ct = default) => inner.CreateSubTaskAsync(parentKey, summary, description, ct);

    public Task<Issue> CreateIssueAsync(string projectKey, string summary, string description, CancellationToken ct = default) => inner.CreateIssueAsync(projectKey, summary, description, ct);
  }

  // REQ-037 AC12: an issue the tracker refuses to read is passed over; the answer still counts.
  [Fact]
  public async Task ReplyAsync_WhenANamedIssueCannotBeRead_ShouldTakeTheAnswerAndAddTheOthers()
  {
    using var app = new DemoApp { ExtraServices = s => s.AddSingleton<IIssueTracker>(sp => new ForbiddenIssues(DemoData.CreateJira(sp.GetRequiredService<TimeProvider>()), "OPS-12")) };
    var service = app.Services.GetRequiredService<RefinementService>();
    var started = await service.StartNewFeatureAsync("Child lock", "Like OPS-12.", "dev");

    var (refinement, outcome) = await service.ReplyAsync(started.Id, "Lock the buttons like OPS-12 and ACME-104", "dev");

    Assert.True(outcome.Accepted);
    Assert.Equal(RefinementStep.Why, refinement.Step);
    Assert.Equal(["Jira ACME-104"], refinement.Context.Select(RefinementContext.Label));
  }

  [Fact]
  public async Task ReplyAsync_WhenTheAnswerIsRefused_ShouldAddNoNamedIssue()
  {
    var refinement = await Service.StartAsync("ACME-102", DemoHarness.User);
    while (refinement.Step != RefinementStep.Rules)
    {
      (refinement, _) = await Service.ReplyAsync(refinement.Id, refinement.Suggestion);
    }

    (refinement, var outcome) = await Service.ReplyAsync(refinement.Id, "the thermostat shall lock, see ACME-104");

    Assert.False(outcome.Accepted);
    Assert.Empty(refinement.Context);
  }

  [Fact]
  public async Task AddMentionedContextAsync_WhenTheDraftNamesAnIssue_ShouldAddItAndRefuseTextWithoutOne()
  {
    var draft = await DraftAsync(Service, await Service.StartNewFeatureAsync("Frost protection", "", "dev"));

    var refinement = await Service.AddMentionedContextAsync(draft.Id, "see ACME-103", "dev");

    Assert.Equal((RefinementState.Drafted, "Jira ACME-103"), (refinement.State, RefinementContext.Label(Assert.Single(refinement.Context))));
    var error = await Assert.ThrowsAsync<RefinementRefusedException>(() => Service.AddMentionedContextAsync(draft.Id, "nothing here", "dev"));
    Assert.Contains("Name a Jira issue", error.Message);
    await Assert.ThrowsAsync<RefinementRefusedException>(() => Service.AddMentionedContextAsync(draft.Id, "ACME-103 again", "dev"));
  }
}
