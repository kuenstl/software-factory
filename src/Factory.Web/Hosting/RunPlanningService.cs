using Factory.Core;
using Factory.Core.Audit;
using Factory.Core.Domain;
using Factory.Core.Execution;
using Factory.Core.Runs;
using Factory.Executors.TaskLoop;
using Factory.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Factory.Web.Hosting;

/// <summary>Plans runs for approved specs (REQ-003) and reports a night's budget.</summary>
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

  public async Task<PlanOutcome> PlanAsync(PlanRequest request, CancellationToken ct = default)
  {
    var factory = (await config.LoadAsync(ct)).RequireValid();
    await using var db = await contexts.CreateDbContextAsync(ct);
    var approved = (await db.Refinements.AsNoTracking().Where(r => r.State == RefinementState.Approved).ToListAsync(ct))
      .GroupBy(r => r.TicketKey)
      .ToDictionary(g => g.Key, g => g.Max(r => r.Id));
    var planned = await db.Runs.CountAsync(r => r.Night == request.Night, ct);
    var outcome = RunPlanner.Plan(request, approved, factory, executors.Select(e => e.Name).ToList(), planned, TaskLoopRunner.SupportedExecutors);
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
      await audit.RecordAsync(request.PlannedBy, "run.plan", $"run {run.Id}", $"{run.TicketKey} {run.RunType} {run.PromptVersion} on {run.Executor}, {(request.StartNow ? "start now" : $"night of {run.Night:yyyy-MM-dd}")}", ct);
    }

    return outcome;
  }

  public async Task<NightBudget> BudgetAsync(DateOnly night, CancellationToken ct = default)
  {
    var factory = (await config.LoadAsync(ct)).RequireValid();
    await using var db = await contexts.CreateDbContextAsync(ct);
    return RunPlanner.Budget(night, await db.Runs.AsNoTracking().Where(r => r.Night == night).ToListAsync(ct), factory);
  }
}
