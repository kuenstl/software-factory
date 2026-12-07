using Factory.Core.Domain;
using Factory.Core.Runs;
using Factory.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Factory.Web.Hosting;

/// <summary>Reads the runs of a night and its morning report (REQ-003, REQ-006).</summary>
public sealed class RunQueries(IDbContextFactory<FactoryDbContext> contexts, RunPlanningService planning)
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
    return MorningReport.Build(chosen, runs);
  }

  private async Task<DateOnly> LatestNightAsync(FactoryDbContext db, CancellationToken ct)
  {
    var nights = await db.Runs.AsNoTracking().Select(r => r.Night).Distinct().ToListAsync(ct);
    return nights.Count > 0 ? nights.Max() : await planning.TonightAsync(ct);
  }
}
