namespace Factory.Core.Domain;

/// <summary>Who did what, and when (REQ-009). Append-only.</summary>
public class AuditEntry
{
  public long Id { get; set; }

  public DateTimeOffset At { get; set; }

  /// <summary>The user name, or <c>factory</c> for the scheduler.</summary>
  public string Actor { get; set; } = "";

  /// <summary>A short verb phrase, e.g. <c>issues.comment</c> or <c>run.start</c>.</summary>
  public string Action { get; set; } = "";

  /// <summary>What it was done to, e.g. <c>ACME-101</c> or <c>run 7</c>.</summary>
  public string Target { get; set; } = "";

  /// <summary>Free text. Never contains tokens.</summary>
  public string Details { get; set; } = "";
}
