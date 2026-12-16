using System.Net;
using Factory.Core.Audit;
using Factory.Core.Domain;
using Factory.Core.Refinement;
using Factory.Persistence;
using Factory.Tests.Support;
using Factory.Web.Api;
using Factory.Web.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Reqnroll;

namespace Factory.Tests.Acceptance.Steps;

/// <summary>
/// Step bindings for withdrawing a spec's approval (REQ-002 AC36, ADR-r836). Part of <see cref="RefinementSteps"/>,
/// so they share its refinement.
/// </summary>
public sealed partial class RefinementSteps
{
  // Through the API, as the refinement page withdraws it.
  [When("I withdraw the approval of the spec")]
  public async Task WhenIWithdrawTheApprovalOfTheSpec()
  {
    using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/refinements/{_refinement!.Id}/unapprove");
    request.Headers.Add(FactoryApi.RequestHeader, "1");
    using var response = await demo.RequireApp().CreateClient().SendAsync(request);
    Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    _commentsBefore = (await Jira.GetIssueAsync(_refinement.TicketKey))!.Comments.Count;
    _refinement = await Service.FindByIdAsync(_refinement.Id);
  }

  [Then(@"^the spec is a draft again and Jira has no new comment on (ACME-\d+)$")]
  public async Task ThenTheSpecIsADraftAgain(string key)
  {
    Assert.Equal((RefinementState.Drafted, null, "demo.developer"), (_refinement!.State, _refinement.ApprovedBy, _refinement.WithdrawnBy));
    Assert.Equal(_commentsBefore, (await Jira.GetIssueAsync(key))!.Comments.Count);
  }

  [Then(@"^Jira has a new comment on (ACME-\d+) that replaces the spec approved earlier$")]
  public async Task ThenJiraHasANewComment(string key)
  {
    var comments = (await Jira.GetIssueAsync(key))!.Comments;
    Assert.Equal(_commentsBefore + 1, comments.Count);
    Assert.Contains(RefinementDraft.ReplacesEarlierSpec, comments[^1].Body);
    Assert.Contains("# Spec: ACME-101", comments[^1].Body);
  }

  [Then("the audit log records withdrawing the approval of {string} by {string}")]
  public async Task ThenTheAuditLogRecordsWithdrawing(string subject, string user)
  {
    var entries = await demo.RequireApp().Services.GetRequiredService<IAuditLog>().ListAsync(50);
    Assert.Contains(entries, e => e.Actor == user && e.Action == "refinement.unapprove" && e.Target == subject);
  }

  [When(@"^the plan of (ACME-\d+) is written and approved$")]
  public Task WhenThePlanIsWrittenAndApproved(string key) => PlanSteps.ApprovePlanAsync(demo.RequireApp().Services, key, User);

  [When(@"^the plan of (ACME-\d+) is written$")]
  public Task WhenThePlanIsWritten(string key) => demo.RequireApp().Services.GetRequiredService<PlanningService>().WriteAsync(key, User);

  // REQ-002 AC36 (ADR-p72h): a withdrawn spec's plan is not approved.
  [Then(@"^approving the plan of (ACME-\d+) is refused because ""(.+)""$")]
  public async Task ThenApprovingThePlanIsRefused(string key, string reason)
  {
    var planning = demo.RequireApp().Services.GetRequiredService<PlanningService>();
    await using var db = await demo.RequireApp().Services.GetRequiredService<IDbContextFactory<FactoryDbContext>>().CreateDbContextAsync();
    var plan = await db.Plans.AsNoTracking().SingleAsync(p => p.TicketKey == key);
    var error = await Assert.ThrowsAsync<PlanRefusedException>(() => planning.ApproveAsync(plan.Id, User));
    Assert.Contains(reason, error.Message);
  }

  [Then("withdrawing the approval of the spec is refused because {string}")]
  public async Task ThenWithdrawingIsRefused(string reason)
  {
    var error = await Assert.ThrowsAsync<RefinementRefusedException>(() => Service.UnapproveAsync(_refinement!.Id, User));
    Assert.Contains(reason, error.Message);
    Assert.Equal(RefinementState.Approved, (await Service.FindByIdAsync(_refinement!.Id))!.State);
  }
}
