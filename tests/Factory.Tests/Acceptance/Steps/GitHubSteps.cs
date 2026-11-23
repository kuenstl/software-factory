using Factory.Connectors.Fakes;
using Factory.Core.Audit;
using Factory.Core.Outbound;
using Factory.Core.Ports;
using Microsoft.Extensions.DependencyInjection;
using Reqnroll;

namespace Factory.Tests.Acceptance.Steps;

/// <summary>Step bindings of GitHub.feature (REQ-017, REQ-018).</summary>
[Binding]
public sealed class GitHubSteps(DemoContext demo)
{
  private IServiceProvider Services => demo.RequireApp().Services;

  private InMemoryWorkflows Workflows => (InMemoryWorkflows)Services.GetRequiredService<IWorkflowService>();

  private async Task<IReadOnlyList<Factory.Core.Domain.AuditEntry>> AuditAsync() => await Services.GetRequiredService<IAuditLog>().ListAsync(500);

  [Then(@"^the card of (ACME-\d+) is in ""(.+)""$")]
  public void ThenTheCardIsIn(string key, string column) => Assert.Equal(column, ((InMemoryBoard)Services.GetRequiredService<ITicketBoard>()).ColumnOf(key));

  [Then(@"^the audit log records the card move of (ACME-\d+) by ""(.+)""$")]
  public async Task ThenTheMoveIsAudited(string key, string actor) =>
    Assert.Contains(await AuditAsync(), e => e.Action == OutboundWriter.TicketMove && e.Target == key && e.Actor == actor);

  [Then(@"^the workflow was dispatched with the run id and the branch ([\w/-]+)$")]
  public void ThenTheWorkflowWasDispatched(string branch) =>
    Assert.Equal(new Dictionary<string, string> { ["run_id"] = "1", ["bundle_branch"] = branch }, Workflows.InputsOf(5_001));

  [Then("no bundle branch is left")]
  public void ThenNoBundleBranchIsLeft() => Assert.Empty(Workflows.Branches);

  [Then("the audit log records the bundle push, the dispatch and the branch removal by {string}")]
  public async Task ThenTheWorkflowWritesAreAudited(string actor)
  {
    var entries = await AuditAsync();
    foreach (var action in new[] { OutboundWriter.BranchPush, OutboundWriter.WorkflowDispatch, OutboundWriter.BranchDelete })
    {
      Assert.Contains(entries, e => e.Action == action && e.Actor == actor && e.Details.StartsWith("GitHub Actions", StringComparison.Ordinal));
    }
  }

  [Then(@"^the audit log has the actions (.+)$")]
  public async Task ThenTheAuditLogHasTheActions(string actions)
  {
    var entries = await AuditAsync();
    foreach (var action in actions.Split(", "))
    {
      Assert.Contains(entries, e => e.Action == action);
    }

    Assert.DoesNotContain(entries, e => e.Action.StartsWith("jira.", StringComparison.Ordinal) || e.Action.StartsWith("bitbucket.", StringComparison.Ordinal));
  }
}
