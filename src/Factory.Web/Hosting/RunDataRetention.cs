using Factory.Core;
using Factory.Core.Audit;
using Factory.Core.Bundles;
using Factory.Core.Domain;
using Factory.Core.Evidence;
using Factory.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Factory.Web.Hosting;

/// <summary>
/// Removes the files of runs that ended more than <c>Factory:Retention:Days</c> days ago (REQ-h8t7, ADR-v68r): the
/// context bundle, the trajectory and the evidence bundle. The run, its result and the audit log stay, so the lists,
/// the run's page and the metrics keep working. Off while the setting is 0.
/// </summary>
public sealed class RunDataRetention(
  IDbContextFactory<FactoryDbContext> contexts,
  BundleStore bundles,
  TrajectoryStore trajectories,
  EvidenceStore evidence,
  IAuditLog audit,
  IOptions<FactoryOptions> options,
  TimeProvider time,
  ILogger<RunDataRetention> log)
{
  /// <summary>The actor of the removal's audit entries.</summary>
  public const string Actor = "factory";

  /// <summary>Removes the files of every run that is old enough and still has them.</summary>
  /// <returns>The ids of the runs whose files were removed, oldest first.</returns>
  public async Task<IReadOnlyList<int>> SweepAsync(CancellationToken ct = default)
  {
    var days = options.Value.Retention.Days;
    if (days <= 0)
    {
      return [];
    }

    var now = time.GetUtcNow();
    var before = now.AddDays(-days);
    List<int> due;
    await using (var db = await contexts.CreateDbContextAsync(ct))
    {
      // SQLite cannot compare DateTimeOffset in SQL; the runs that still have files are few after the first sweep.
      var ended = await db.Runs.AsNoTracking()
        .Where(r => r.DataRemovedAt == null && r.FinishedAt != null && r.Status != RunStatus.Planned && r.Status != RunStatus.Running)
        .Select(r => new { r.Id, r.FinishedAt })
        .ToListAsync(ct);
      due = ended.Where(r => r.FinishedAt < before).Select(r => r.Id).Order().ToList();
    }

    var removed = new List<int>();
    foreach (var id in due)
    {
      ct.ThrowIfCancellationRequested();
      try
      {
        await RemoveAsync(id, days, now);
        removed.Add(id);
      }
      catch (Exception e) when (e is IOException or UnauthorizedAccessException)
      {
        // A file in use: the run keeps its files and the next sweep tries again.
        log.LogWarning(e, "The files of run {RunId} could not be removed", id);
      }
    }

    return removed;
  }

  // Files first: a run marked as removed never keeps files nobody would look for.
  private async Task RemoveAsync(int runId, int days, DateTimeOffset now)
  {
    var bytes = bundles.Remove(runId) + trajectories.Remove(runId) + evidence.Remove(runId);
    string? sha;
    await using (var db = await contexts.CreateDbContextAsync(CancellationToken.None))
    {
      var run = await db.Runs.Include(r => r.Result).SingleAsync(r => r.Id == runId, CancellationToken.None);
      run.DataRemovedAt = now;
      run.BundlePath = null;
      if (run.Result is not null)
      {
        run.Result.TrajectoryPath = null;
      }

      sha = run.EvidenceSha256;
      await db.SaveChangesAsync(CancellationToken.None);
    }

    var hash = sha is null ? "it had no evidence bundle" : $"evidence SHA-256 {sha}";
    await audit.RecordAsync(Actor, "run.data.remove", $"run {runId}", $"ended more than {days} days ago; {bytes} bytes removed; {hash}", CancellationToken.None);
  }
}
