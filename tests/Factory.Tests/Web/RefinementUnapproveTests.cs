using Factory.Core.Audit;
using Factory.Core.Domain;
using Factory.Core.Ports;
using Factory.Core.Refinement;
using Factory.Persistence;
using Factory.Tests.Support;
using Factory.Web.Hosting;
using Microsoft.EntityFrameworkCore;

namespace Factory.Tests.Web;

/// <summary>
/// REQ-002 AC36 (ADR-r836): an approved spec's approval can be withdrawn, so it is a draft again that can be sent back
/// to the chat; refused while its plan is approved or a run of the ticket has not ended.
/// </summary>
public sealed class RefinementUnapproveTests : IDisposable
{
  private readonly DemoHarness _demo = new();

  public void Dispose() => _demo.Dispose();

  private RefinementService Service => _demo.Service<RefinementService>();

  private IIssueTracker Tracker => _demo.Service<IIssueTracker>();

  private async Task<Refinement> ApprovedAsync(string key = "ACME-101")
  {
    await _demo.ApproveSpecAsync(key);
    return (await Service.FindAsync(key))!;
  }

  [Fact]
  public async Task UnapproveAsync_WhenTheSpecIsApproved_ShouldMakeItADraftAndKeepTheDraft()
  {
    var approved = await ApprovedAsync();
    var comments = (await Tracker.GetIssueAsync("ACME-101"))!.Comments.Count;

    var draft = await Service.UnapproveAsync(approved.Id, DemoHarness.User);

    Assert.Equal((RefinementState.Drafted, null, null, null), (draft.State, draft.ApprovedBy, draft.ApprovedAt, draft.SpecCommentId));
    Assert.Equal((DemoHarness.User, true), (draft.WithdrawnBy, draft.WithdrawnAt is not null));
    Assert.Equal((approved.Spec, approved.HiddenScenarios.Count), (draft.Spec, draft.HiddenScenarios.Count));
    Assert.All(RefinementDraft.DefinitionOfReady(draft), c => Assert.True(c.Met, c.Label));
    // Nothing is written to the tracker.
    Assert.Equal(comments, (await Tracker.GetIssueAsync("ACME-101"))!.Comments.Count);
    var audit = await _demo.Service<IAuditLog>().ListAsync(50);
    Assert.Contains(audit, e => e.Action == "refinement.unapprove" && e.Target == "ACME-101" && e.Actor == DemoHarness.User);
  }

  [Fact]
  public async Task SendBackAsync_WhenTheApprovalWasWithdrawn_ShouldReturnToTheChat()
  {
    var approved = await ApprovedAsync();
    await Service.UnapproveAsync(approved.Id, DemoHarness.User);

    var sent = await Service.SendBackAsync(approved.Id, "A rule for holidays is missing", DemoHarness.User);

    Assert.Equal((RefinementState.Grilling, RefinementStep.Rules), (sent.State, sent.Step));
    Assert.Equal(ChatAuthor.Agent, sent.Messages[^1].From);
  }

  [Fact]
  public async Task ApproveAsync_WhenTheApprovalWasWithdrawn_ShouldWriteANewCommentThatReplacesTheEarlierSpec()
  {
    var approved = await ApprovedAsync();
    var comments = (await Tracker.GetIssueAsync("ACME-101"))!.Comments.Count;
    await Service.UnapproveAsync(approved.Id, DemoHarness.User);

    var again = await Service.ApproveAsync(approved.Id, DemoHarness.User);

    Assert.Equal(RefinementState.Approved, again.State);
    Assert.NotEqual(approved.SpecCommentId, again.SpecCommentId);
    var issue = (await Tracker.GetIssueAsync("ACME-101"))!;
    Assert.Equal(comments + 1, issue.Comments.Count);
    Assert.Contains(RefinementDraft.ReplacesEarlierSpec, issue.Comments[^1].Body);
    Assert.DoesNotContain(RefinementDraft.ReplacesEarlierSpec, issue.Comments[^2].Body);
  }

  [Fact]
  public async Task UnapproveAsync_WhenThePlanIsApproved_ShouldRefuseAndKeepTheApproval()
  {
    await _demo.ApproveAsync("ACME-101");
    var approved = (await Service.FindAsync("ACME-101"))!;

    var refused = await Assert.ThrowsAsync<RefinementRefusedException>(() => Service.UnapproveAsync(approved.Id, DemoHarness.User));

    Assert.Equal("The plan of the spec is approved; withdraw the plan's approval first.", refused.Message);
    Assert.Equal(RefinementState.Approved, (await Service.FindAsync("ACME-101"))!.State);
  }

  [Fact]
  public async Task UnapproveAsync_WhenARunOfTheTicketHasNotEnded_ShouldRefuse()
  {
    var approved = await ApprovedAsync();
    var plan = await _demo.Service<PlanningService>().WriteAsync("ACME-101", DemoHarness.User);
    var started = await _demo.Service<PlanApprovalService>().ApproveAndStartAsync(plan.Id, DemoHarness.User);
    Assert.Empty(started.Start.Problems);
    // A run whose plan is no longer approved, e.g. one started before a plan approval was withdrawn some other way.
    await using (var db = await _demo.Service<IDbContextFactory<FactoryDbContext>>().CreateDbContextAsync())
    {
      (await db.Plans.SingleAsync(p => p.Id == plan.Id)).State = PlanState.Drafted;
      (await db.Runs.SingleAsync(r => r.PlanId == plan.Id)).Status = RunStatus.Running;
      await db.SaveChangesAsync();
    }

    var refused = await Assert.ThrowsAsync<RefinementRefusedException>(() => Service.UnapproveAsync(approved.Id, DemoHarness.User));

    Assert.Contains("has not ended", refused.Message);
  }

  [Fact]
  public async Task UnapproveAsync_WhenTheSpecIsADraft_ShouldRefuse()
  {
    var draft = await Service.StartAsync("ACME-101", DemoHarness.User);

    var refused = await Assert.ThrowsAsync<RefinementRefusedException>(() => Service.UnapproveAsync(draft.Id, DemoHarness.User));

    Assert.Equal("The spec is not approved; there is no approval to withdraw.", refused.Message);
  }

  [Fact]
  public async Task UnapproveAsync_WhenTheSpecWasApprovedWithSubTasks_ShouldRefuse()
  {
    var approved = await ApprovedAsync();
    await using (var db = await _demo.Service<IDbContextFactory<FactoryDbContext>>().CreateDbContextAsync())
    {
      var stored = await db.Refinements.SingleAsync(r => r.Id == approved.Id);
      stored.SubTasks = [.. stored.SubTasks.Select(t => new SubTask { Summary = t.Summary, Description = t.Description, JiraKey = "ACME-900" })];
      await db.SaveChangesAsync();
    }

    var refused = await Assert.ThrowsAsync<RefinementRefusedException>(() => Service.UnapproveAsync(approved.Id, DemoHarness.User));

    Assert.Contains("refine the ticket again", refused.Message);
  }

  [Fact]
  public async Task UnapproveAsync_WhenTheRefinementDoesNotExist_ShouldBeNotFound() =>
    await Assert.ThrowsAsync<KeyNotFoundException>(() => Service.UnapproveAsync(999, DemoHarness.User));

  [Fact]
  public async Task DiscardAsync_WhenTheApprovalWasWithdrawn_ShouldRefuse()
  {
    var approved = await ApprovedAsync();
    await Service.UnapproveAsync(approved.Id, DemoHarness.User);

    var refused = await Assert.ThrowsAsync<RefinementRefusedException>(() => Service.DiscardAsync(approved.Id, DemoHarness.User));

    Assert.Contains("cannot be discarded", refused.Message);
    Assert.NotNull(await Service.FindByIdAsync(approved.Id));
  }

  [Fact]
  public async Task ApproveAsync_WhenANewFeaturesApprovalWasWithdrawn_ShouldCreateNoSecondIssueAndKeepItsName()
  {
    var feature = await Service.StartNewFeatureAsync("Keep pipes from freezing.", DemoHarness.User);
    while (feature.Step != RefinementStep.Done)
    {
      (feature, _) = await Service.ReplyAsync(feature.Id, feature.Suggestion.Length > 0 ? feature.Suggestion : "Residents keep their pipes safe.");
    }

    var approved = await Service.CheckAndApproveAsync(feature.Id, DemoHarness.User);
    var issues = (await Tracker.ListIssuesAsync("ACME")).Count;

    var draft = await Service.UnapproveAsync(approved.Id, DemoHarness.User);
    Assert.DoesNotContain(await Service.ListNewFeaturesAsync(), r => r.Id == draft.Id);
    var renamed = await Assert.ThrowsAsync<RefinementRefusedException>(() =>
      Service.UpdateDraftAsync(draft.Id, draft.Spec, draft.SubTasks, name: "Another name"));
    Assert.Contains("already exists", renamed.Message);
    // The same name and type, as the page sends them with every save, are taken.
    await Service.UpdateDraftAsync(draft.Id, draft.Spec, draft.SubTasks, name: draft.FeatureSummary, issueType: draft.FeatureIssueType);
    var again = await Service.ApproveAsync(draft.Id, DemoHarness.User);

    Assert.Equal((RefinementState.Approved, approved.TicketKey), (again.State, again.TicketKey));
    Assert.Equal(issues, (await Tracker.ListIssuesAsync("ACME")).Count);
  }
}
