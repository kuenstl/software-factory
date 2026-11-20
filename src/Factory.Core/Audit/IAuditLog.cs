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
}
