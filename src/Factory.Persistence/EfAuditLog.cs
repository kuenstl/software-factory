using Factory.Core.Audit;
using Factory.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace Factory.Persistence;

/// <summary>The audit log in the factory database (REQ-009).</summary>
public sealed class EfAuditLog(IDbContextFactory<FactoryDbContext> contexts, TimeProvider time) : IAuditLog
{
  public async Task RecordAsync(string actor, string action, string target, string details, CancellationToken ct = default)
  {
    await using var db = await contexts.CreateDbContextAsync(ct);
    db.AuditEntries.Add(new AuditEntry
    {
      At = time.GetUtcNow(),
      Actor = actor,
      Action = action,
      Target = target,
      Details = details,
    });
    await db.SaveChangesAsync(ct);
  }

  public async Task<IReadOnlyList<AuditEntry>> ListAsync(int max, CancellationToken ct = default)
  {
    await using var db = await contexts.CreateDbContextAsync(ct);
    // Ordered by id: entries are append-only, and SQLite cannot order by DateTimeOffset.
    return await db.AuditEntries.AsNoTracking().OrderByDescending(e => e.Id).Take(max).ToListAsync(ct);
  }

  public async Task<AuditPage> PageAsync(long? from, int pageSize, CancellationToken ct = default)
  {
    await using var db = await contexts.CreateDbContextAsync(ct);
    var newestFirst = db.AuditEntries.AsNoTracking().OrderByDescending(e => e.Id);
    var entries = from is { } oldest
      ? await newestFirst.Where(e => e.Id >= oldest).ToListAsync(ct)
      : await newestFirst.Take(pageSize).ToListAsync(ct);
    var below = entries.Count > 0 ? entries[^1].Id : from ?? long.MaxValue;
    var next = await newestFirst.Where(e => e.Id < below).Take(pageSize).Select(e => e.Id).ToListAsync(ct);
    return new AuditPage(entries, next.Count > 0 ? next[^1] : null);
  }
}
