using Factory.Connectors.Fakes;
using Factory.Core.Domain;
using Factory.Core.Ports;
using Factory.Persistence;
using Factory.Tests.Support;
using Factory.Web.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Factory.Tests.Refinements;

/// <summary>REQ-jby9 AC4, AC5: the issue type of a new feature, and what its issue is created with.</summary>
public sealed class FeatureIssueTypeTests : IDisposable
{
  private readonly DemoApp _app = new();

  public void Dispose() => _app.Dispose();

  private RefinementService Service => _app.Services.GetRequiredService<RefinementService>();

  private IIssueTracker Jira => _app.Services.GetRequiredService<IIssueTracker>();

  private async Task<Refinement> DraftAsync(Refinement refinement)
  {
    while (refinement.Step != RefinementStep.Done)
    {
      (refinement, _) = await Service.ReplyAsync(refinement.Id, refinement.Suggestion);
    }

    return refinement;
  }

  [Fact]
  public async Task ApproveAsync_WhenANewFeatureIsABug_ShouldCreateTheIssueAndTheTicketAsABug()
  {
    var draft = await DraftAsync(await Service.StartNewFeatureAsync("Frost protection", "dev"));
    await Service.UpdateDraftAsync(draft.Id, draft.Spec, draft.SubTasks, issueType: "bug");

    var approved = await Service.CheckAndApproveAsync(draft.Id, "dev");

    Assert.Equal("Bug", (await Jira.GetIssueAsync(approved.TicketKey))!.IssueType);
    await using var db = await _app.Services.GetRequiredService<IDbContextFactory<FactoryDbContext>>().CreateDbContextAsync();
    Assert.Equal("Bug", (await db.Tickets.SingleAsync(t => t.Key == approved.TicketKey)).IssueType);
  }

  [Fact]
  public async Task ApproveAsync_WhenNoTypeIsChosen_ShouldCreateTheDefaultTypeWithTheRulesAsAcceptanceCriteria()
  {
    var draft = await DraftAsync(await Service.StartNewFeatureAsync("Frost protection", "dev"));

    var approved = await Service.CheckAndApproveAsync(draft.Id, "dev");

    var issue = (await Jira.GetIssueAsync(approved.TicketKey))!;
    Assert.Equal("Story", issue.IssueType);
    Assert.Equal(approved.Answers.Rules.Select(r => r.Display), issue.AcceptanceCriteria);
  }

  [Fact]
  public async Task UpdateDraftAsync_WhenTheTypeIsNotOneOfTheTrackers_ShouldRefuseNamingTheTypes()
  {
    var draft = await DraftAsync(await Service.StartNewFeatureAsync("Frost protection", "dev"));

    var refused = await Assert.ThrowsAsync<RefinementRefusedException>(() => Service.UpdateDraftAsync(draft.Id, draft.Spec, draft.SubTasks, issueType: "Epic"));

    Assert.Equal("A new feature can be a Story, Bug, Task, not a Epic.", refused.Message);
  }

  [Fact]
  public async Task UpdateDraftAsync_WhenTheRefinementIsATicket_ShouldRefuseATypeChoice()
  {
    var draft = await DraftAsync(await Service.StartAsync("ACME-101", "dev"));

    var refused = await Assert.ThrowsAsync<RefinementRefusedException>(() => Service.UpdateDraftAsync(draft.Id, draft.Spec, draft.SubTasks, issueType: "Bug"));

    Assert.Contains("Only a new feature has an issue type", refused.Message);
  }

  [Fact]
  public async Task UpdateDraftAsync_WhenTheTypeIsEmpty_ShouldGoBackToTheDefault()
  {
    var draft = await DraftAsync(await Service.StartNewFeatureAsync("Frost protection", "dev"));
    await Service.UpdateDraftAsync(draft.Id, draft.Spec, draft.SubTasks, issueType: "Task");

    var updated = await Service.UpdateDraftAsync(draft.Id, draft.Spec, draft.SubTasks, issueType: " ");

    Assert.Equal("", updated.FeatureIssueType);
  }
}
