using Factory.Core.Audit;
using Factory.Core.Refinement;
using Factory.Tests.Support;
using Factory.Web.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Reqnroll;

namespace Factory.Tests.Acceptance.Steps;

/// <summary>
/// Step bindings for starting over and discarding a refinement (REQ-002 AC33, AC34, ADR-gzq6). Part of
/// <see cref="RefinementSteps"/>, so they share its refinement.
/// </summary>
public sealed partial class RefinementSteps
{
  [Then("the agent read the code {int} times")]
  public void ThenTheAgentReadTheCode(int times) =>
    Assert.Equal(times, Assert.IsType<CountingRefinementAgent>(demo.RequireApp().Services.GetRequiredService<IRefinementAgent>()).Reads);

  [When("I discard the refinement")]
  public Task WhenIDiscardTheRefinement() => Service.DiscardAsync(_refinement!.Id, User);

  [Then("the audit log records discarding {string} by {string}")]
  public async Task ThenTheAuditLogRecordsDiscarding(string subject, string user)
  {
    var entries = await demo.RequireApp().Services.GetRequiredService<IAuditLog>().ListAsync(50);
    Assert.Contains(entries, e => e.Actor == user && e.Action == "refinement.discard" && e.Target.StartsWith(subject, StringComparison.Ordinal));
  }

  [Then("discarding the refinement is refused because {string}")]
  public async Task ThenDiscardingIsRefused(string reason)
  {
    var error = await Assert.ThrowsAsync<RefinementRefusedException>(() => Service.DiscardAsync(_refinement!.Id, User));
    Assert.StartsWith(reason, error.Message);
    Assert.NotNull(await Service.FindByIdAsync(_refinement!.Id));
  }

  [Then("the new feature is no longer listed or waiting in Needs you")]
  public async Task ThenTheNewFeatureIsGone()
  {
    Assert.DoesNotContain(await Service.ListNewFeaturesAsync(), r => r.Id == _refinement!.Id);
    var items = await demo.RequireApp().Services.GetRequiredService<AttentionSource>().LoadAsync();
    Assert.DoesNotContain(items, i => i.RefinementId == _refinement!.Id);
  }
}
