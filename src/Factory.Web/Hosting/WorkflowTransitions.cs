using Factory.Core.Outbound;
using Factory.Core.Ports;

namespace Factory.Web.Hosting;

/// <summary>
/// Moves a ticket in the team's workflow at a step of the factory's work (REQ-jby9 AC6), through the one
/// audited write path. A move that fails is audited as failed there and logged here; it never fails the
/// approval or the run that asked for it.
/// </summary>
public sealed class WorkflowTransitions(OutboundWriter outbound, ILogger<WorkflowTransitions> log)
{
  public async Task MoveAsync(string actor, string issueKey, WorkflowStep step, CancellationToken ct = default)
  {
    try
    {
      await outbound.MoveJiraIssueAsync(actor, issueKey, step, ct);
    }
    catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested)
    {
      // The audit log names the issue and the reason; the log only says that a move failed.
      log.LogWarning("The ticket could not be moved in the workflow at {Step}: {Reason}", step, e.GetType().Name);
    }
  }
}
