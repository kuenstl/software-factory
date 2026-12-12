using Factory.Core.Configuration;
using Factory.Core.Domain;
using Factory.Core.Runs;
using Factory.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Factory.Web.Hosting;

/// <summary>Reads the runs of a night, the latest runs, the station times and the metrics (REQ-003, REQ-006, REQ-023, REQ-035).</summary>
public sealed class RunQueries(IDbContextFactory<FactoryDbContext> contexts, FactoryConfigSource config)
{
  /// <summary>The runs planned for a night, in planning order.</summary>
  public async Task<IReadOnlyList<Run>> OfNightAsync(DateOnly night, CancellationToken ct = default)
  {
    await using var db = await contexts.CreateDbContextAsync(ct);
    return await db.Runs.AsNoTracking().Where(r => r.Night == night).OrderBy(r => r.Id).ToListAsync(ct);
  }

  /// <summary>
  /// The latest runs, newest first, for the Implementation page (REQ-006 AC1): the latest <see cref="RunList.Latest"/>,
  /// or with <paramref name="from"/> every run from that id on.
  /// </summary>
  /// <param name="from">The id of the oldest run to list; <c>null</c> for the latest ones.</param>
  public async Task<RunListData> LatestAsync(int? from = null, CancellationToken ct = default)
  {
    await using var db = await contexts.CreateDbContextAsync(ct);
    var newestFirst = db.Runs.AsNoTracking().OrderByDescending(r => r.Id);
    var runs = from is { } oldest
      ? await newestFirst.Include(r => r.Result).Where(r => r.Id >= oldest).ToListAsync(ct)
      : await newestFirst.Include(r => r.Result).Take(RunList.Latest).ToListAsync(ct);
    var below = runs.Count > 0 ? runs[^1].Id : from ?? int.MaxValue;
    var next = await newestFirst.Where(r => r.Id < below).Take(RunList.Latest).Select(r => r.Id).ToListAsync(ct);
    // The budget as factory/ sets it now, not when the run ran (REQ-006 business rules).
    var tokenBudgets = (await RunTypesAsync(ct)).ToDictionary(t => t.Name, t => t.Budget.MaxTokens);
    return RunList.Build(runs, tokenBudgets, runs.Count) with { Older = next.Count > 0 ? next[^1] : null };
  }

  /// <summary>One run with its result, as its own page shows it (REQ-006 AC9).</summary>
  /// <exception cref="KeyNotFoundException">There is no run <paramref name="runId"/>.</exception>
  public async Task<ReportRow> OneAsync(int runId, CancellationToken ct = default)
  {
    await using var db = await contexts.CreateDbContextAsync(ct);
    var run = await db.Runs.AsNoTracking().Include(r => r.Result).SingleOrDefaultAsync(r => r.Id == runId, ct)
      ?? throw new KeyNotFoundException($"Run {runId} does not exist");
    var tokenBudgets = (await RunTypesAsync(ct)).ToDictionary(t => t.Name, t => t.Budget.MaxTokens);
    return RunList.Row(run, tokenBudgets);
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

  /// <summary>The factory's metrics over all stored runs (REQ-035).</summary>
  public async Task<MetricsData> MetricsAsync(CancellationToken ct = default)
  {
    await using var db = await contexts.CreateDbContextAsync(ct);
    var runs = await db.Runs.AsNoTracking().Include(r => r.Result).ToListAsync(ct);
    var refinements = await db.Refinements.AsNoTracking().ToListAsync(ct);
    var reviews = await db.PullRequestReviews.AsNoTracking().ToListAsync(ct);
    var findings = await db.ReviewFindings.AsNoTracking().ToListAsync(ct);
    // Runs of report-level run types (REQ-024 autonomy) list findings instead of a pull request.
    var reportRunTypes = (await RunTypesAsync(ct)).Where(t => t.Autonomy == Autonomy.Report).Select(t => t.Name).ToHashSet();
    return FactoryMetrics.Build(runs, refinements, reviews, findings, reportRunTypes);
  }

  private async Task<List<RunTypeConfig>> RunTypesAsync(CancellationToken ct) =>
    (await config.LoadAsync(ct)).Config?.RunTypes.Values.ToList() ?? [];
}
