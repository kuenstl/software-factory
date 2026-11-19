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
}
