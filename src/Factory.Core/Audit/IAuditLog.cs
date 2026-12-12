using Factory.Core.Domain;

namespace Factory.Core.Audit;

/// <summary>
/// Extension point: the append-only audit log (REQ-009). Every outbound
/// write and every start, approval and post is recorded through it.
/// </summary>
public interface IAuditLog
{
  /// <summary>Appends an entry stamped with the current time.</summary>
  Task RecordAsync(string actor, string action, string target, string details, CancellationToken ct = default);

  /// <summary>The newest entries first.</summary>
  Task<IReadOnlyList<AuditEntry>> ListAsync(int max, CancellationToken ct = default);

  /// <summary>
  /// The entries the audit log page shows (REQ-009 AC2), newest first: the latest <paramref name="pageSize"/>,
  /// or with <paramref name="from"/> every entry from that id on.
  /// </summary>
  /// <param name="from">The id of the oldest entry to show; <c>null</c> for the latest page.</param>
  /// <param name="pageSize">How many entries one page holds.</param>
  Task<AuditPage> PageAsync(long? from, int pageSize, CancellationToken ct = default);
}

/// <summary>Audit entries, newest first, and where the list would reach with one page more (REQ-009 AC2).</summary>
/// <param name="Older">The <c>from</c> that adds the next page of older entries; <c>null</c> when there are none.</param>
public sealed record AuditPage(IReadOnlyList<AuditEntry> Entries, long? Older);
