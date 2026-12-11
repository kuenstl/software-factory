namespace Factory.Core.Domain;

/// <summary>
/// The orchestrator's local snapshot of a Jira issue the factory works on.
/// Jira stays the source of truth; the snapshot records what a refinement
/// or run was based on (REQ-001).
/// </summary>
public class Ticket
{
  public int Id { get; set; }

  /// <summary>The Jira issue key, e.g. <c>ACME-101</c>. Unique.</summary>
  public string Key { get; set; } = "";

  public string Summary { get; set; } = "";

  /// <summary>Untrusted text from Jira: goes into prompts only as delimited data.</summary>
  public string Description { get; set; } = "";

  public List<string> AcceptanceCriteria { get; set; } = [];

  /// <summary>The Jira issue type name (e.g. <c>Story</c>, <c>Bug</c>); it picks the run type (REQ-010 AC10).</summary>
  public string IssueType { get; set; } = "";

  /// <summary>The Jira workflow status name at the time of the last sync.</summary>
  public string Status { get; set; } = "";

  public DateTimeOffset SyncedAt { get; set; }
}
