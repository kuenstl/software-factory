using Factory.Core.Domain;
using Factory.Core.Runs;

namespace Factory.Web.Hosting;

/// <summary>A plan after "Approve and start" or "Start run", and whether its run was started.</summary>
/// <param name="Start">The outcome of starting its run; its problems say why a start was refused.</param>
public sealed record PlanStart(ImplementationPlan Plan, PlanOutcome Start);

/// <summary>
/// Approving a plan starts its run (REQ-003 AC1, ADR-0051): the person decides once, the factory picks
/// the run type from the plan, the default prompt version and the first executor. A refused start leaves
/// the plan approved, so <see cref="StartAsync"/> can try again.
/// </summary>
public sealed class PlanApprovalService(PlanningService planning, RunPlanningService runs)
{
  /// <summary>Approves the plan when its five checks pass, then starts its run.</summary>
  public async Task<PlanStart> ApproveAndStartAsync(int planId, string user, CancellationToken ct = default)
  {
    var plan = await planning.ApproveAsync(planId, user, ct);
    return new PlanStart(plan, await runs.StartPlanAsync(plan, user, ct));
  }

  /// <summary>Starts the run of an approved plan again, e.g. after the night's limit refused it.</summary>
  public async Task<PlanStart> StartAsync(int planId, string user, CancellationToken ct = default)
  {
    var plan = await planning.RequireApprovedAsync(planId, ct);
    return new PlanStart(plan, await runs.StartPlanAsync(plan, user, ct));
  }
}
