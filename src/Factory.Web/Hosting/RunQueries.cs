using Factory.Core.Domain;
using Factory.Core.Runs;
using Factory.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Factory.Web.Hosting;

/// <summary>Reads the runs of a night, its morning report and the station times (REQ-003, REQ-006, REQ-023).</summary>
public sealed class RunQueries(IDbContextFactory<FactoryDbContext> contexts, RunPlanningService planning, FactoryConfigSource config)
{
  /// <summary>The runs planned for a night, in planning order.</summary>
  public async Task<IReadOnlyList<Run>> OfNightAsync(DateOnly night, CancellationToken ct = default)
  {
    await using var db = await contexts.CreateDbContextAsync(ct);
    return await db.Runs.AsNoTracking().Where(r => r.Night == night).OrderBy(r => r.Id).ToListAsync(ct);
  }

  /// <summary>The morning report of a night; without one, of the latest night that has runs, else of tonight.</summary>
  public async Task<MorningReportData> MorningReportAsync(DateOnly? night, CancellationToken ct = default)
  {
    await using var db = await contexts.CreateDbContextAsync(ct);
    var chosen = night ?? await LatestNightAsync(db, ct);
    var runs = await db.Runs.AsNoTracking().Include(r => r.Result).Where(r => r.Night == chosen).ToListAsync(ct);
    // Runs of report-level run types (REQ-024 autonomy) list findings instead of a pull request.
    var runTypes = (await config.LoadAsync(ct)).Config?.RunTypes.Values.ToList() ?? [];
    var reportRunTypes = runTypes.Where(t => t.Autonomy == Factory.Core.Configuration.Autonomy.Report).Select(t => t.Name).ToHashSet();
    // The budget as factory/ sets it now, not when the run ran (REQ-006 business rules).
    var tokenBudgets = runTypes.ToDictionary(t => t.Name, t => t.Budget.MaxTokens);
    return MorningReport.Build(chosen, runs, reportRunTypes, tokenBudgets);
  }

  /// <summary>Time per station over all finished runs, and the bottleneck (REQ-023).</summary>
  public async Task<StationReport> StationTimesAsync(CancellationToken ct = default)
  {
    await using var db = await contexts.CreateDbContextAsync(ct);
    var runs = await db.Runs.AsNoTracking().Include(r => r.Result).ToListAsync(ct);
    var refinements = await db.Refinements.AsNoTracking().ToListAsync(ct);
    var reviews = await db.PullRequestReviews.AsNoTracking().ToListAsync(ct);
    return StationTimes.Build(runs, refinements, reviews);
  }

  private async Task<DateOnly> LatestNightAsync(FactoryDbContext db, CancellationToken ct)
  {
    var nights = await db.Runs.AsNoTracking().Select(r => r.Night).Distinct().ToListAsync(ct);
    return nights.Count > 0 ? nights.Max() : await planning.TonightAsync(ct);
  }
}
