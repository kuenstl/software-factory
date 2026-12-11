using Factory.Connectors.Http;

namespace Factory.Connectors.Jira;

/// <summary>The <c>Factory:Jira</c> configuration section. Customer-specific.</summary>
public sealed class JiraOptions : ConnectorOptions
{
  public const string Section = "Factory:Jira";

  public JiraOptions()
  {
    TokenSecret = "jira-token";
  }

  /// <summary>The name of the sub-task issue type in this Jira (default <c>Sub-task</c>).</summary>
  public string SubTaskIssueType { get; set; } = "Sub-task";

  /// <summary>The issue type a new feature is created as on approval (REQ-037 AC8; default <c>Story</c>).</summary>
  public string FeatureIssueType { get; set; } = "Story";

  /// <summary>
  /// The id of the custom field holding acceptance criteria, e.g.
  /// <c>customfield_10200</c>, one criterion per line. Jira has no standard
  /// field for them; leave empty when the team does not keep them in Jira.
  /// </summary>
  public string? AcceptanceCriteriaField { get; set; }

  /// <summary>Page size for searches (Jira's default is 50).</summary>
  public int PageSize { get; set; } = 100;
}
