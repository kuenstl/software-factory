using Factory.Core;
using Factory.Core.Audit;
using Factory.Core.Domain;
using Factory.Core.Execution;
using Factory.Core.Runs;
using Factory.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Factory.Web.Hosting;

/// <summary>Starts runs for approved plans (REQ-003, REQ-034) and reports a night's budget.</summary>
public sealed class RunPlanningService(
  IDbContextFactory<FactoryDbContext> contexts,
  FactoryConfigSource config,
  IEnumerable<IExecutor> executors,
  IAuditLog audit,
  TimeProvider time)
{
  /// <summary>The night "tonight" means right now.</summary>
  public async Task<DateOnly> TonightAsync(CancellationToken ct = default) =>
    NightClock.NightOf(time.GetLocalNow(), (await config.LoadAsync(ct)).RequireValid().Budgets.Night);

  // One plan at a time: the count of a night's runs and their insert must not interleave, or two
  // people planning at once could pass maxRunsPerNight together (REQ-003 AC6).
  private readonly SemaphoreSlim _planning = new(1, 1);

  public async Task<PlanOutcome> PlanAsync(PlanRequest request, CancellationToken ct = default)
  {
    await _planning.WaitAsync(ct);
    try
    {
      return await PlanOnceAsync(request, ct);
    }
    finally
    {
      _planning.Release();
    }
  }

  private async Task<PlanOutcome> PlanOnceAsync(PlanRequest request, CancellationToken ct)
  {
    var factory = (await config.LoadAsync(ct)).RequireValid();
    await using var db = await contexts.CreateDbContextAsync(ct);
    var approved = await ApprovedPlansAsync(db, ct);
    var planned = await db.Runs.CountAsync(r => r.Night == request.Night, ct);
    var outcome = RunPlanner.Plan(request, approved, factory, executors.Select(e => e.Name).ToList(), planned);
    if (!outcome.Accepted)
    {
      return outcome;
    }

    db.Runs.AddRange(outcome.Runs);
    await db.SaveChangesAsync(ct);
    RunPlanner.GroupExperiments(outcome.Runs);
    await db.SaveChangesAsync(ct);
    foreach (var run in outcome.Runs)
    {
      await audit.RecordAsync(request.PlannedBy, "run.plan", $"run {run.Id}", $"{run.TicketKey} {run.RunType} {run.PromptVersion} on {run.Executor}, plan {run.PlanId?.ToString() ?? "none"}, night of {run.Night:yyyy-MM-dd}", ct);
    }

    return outcome;
  }

  /// <summary>
  /// The approved plan of each ticket (REQ-034 AC8): the one written from the ticket's latest
  /// approved refinement. A plan of an older refinement no longer counts.
  /// </summary>
  public static async Task<IReadOnlyDictionary<string, ApprovedPlan>> ApprovedPlansAsync(FactoryDbContext db, CancellationToken ct)
  {
    var latestApproved = (await db.Refinements.AsNoTracking().Where(r => r.State == RefinementState.Approved).Select(r => new { r.TicketKey, r.Id }).ToListAsync(ct))
      .GroupBy(r => r.TicketKey)
      .ToDictionary(g => g.Key, g => g.Max(r => r.Id));
    var plans = await db.Plans.AsNoTracking().Where(p => p.State == PlanState.Approved).Select(p => new { p.TicketKey, p.RefinementId, p.Id }).ToListAsync(ct);
    return plans
      .Where(p => latestApproved.TryGetValue(p.TicketKey, out var refinement) && refinement == p.RefinementId)
      .GroupBy(p => p.TicketKey)
      .ToDictionary(g => g.Key, g => new ApprovedPlan(g.First().RefinementId, g.Max(p => p.Id)));
  }

  public async Task<NightBudget> BudgetAsync(DateOnly night, CancellationToken ct = default)
  {
    var factory = (await config.LoadAsync(ct)).RequireValid();
    await using var db = await contexts.CreateDbContextAsync(ct);
    return RunPlanner.Budget(night, await db.Runs.AsNoTracking().Where(r => r.Night == night).ToListAsync(ct), factory);
  }
}
