using System.Text.Json;
using System.Text.RegularExpressions;
using Factory.Connectors.Http;

namespace Factory.Connectors.Jira;

/// <summary>The <c>Factory:Jira</c> configuration section. Customer-specific (REQ-jby9, ADR-gcr8).</summary>
public sealed partial class JiraOptions : ConnectorOptions
{
  public const string Section = "Factory:Jira";

  /// <summary>Fields the factory sets itself on the issues it creates; <see cref="FeatureFields"/> and <see cref="SubTaskFields"/> may not name them.</summary>
  public static readonly IReadOnlySet<string> OwnFields = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "project", "summary", "description", "issuetype", "parent" };

  public JiraOptions()
  {
    TokenSecret = "jira-token";
  }

  /// <summary>The name of the sub-task issue type in this Jira (default <c>Sub-task</c>).</summary>
  public string SubTaskIssueType { get; set; } = "Sub-task";

  /// <summary>The issue type a new feature is created as on approval (REQ-037 AC8; default <c>Story</c>), when <see cref="FeatureIssueTypes"/> is empty.</summary>
  public string FeatureIssueType { get; set; } = "Story";

  /// <summary>
  /// The issue types a new feature can be created as, the default first (REQ-jby9 AC4), e.g.
  /// <c>[Story, Bug, Task]</c>. Empty: <see cref="FeatureIssueType"/> alone.
  /// </summary>
  public List<string> FeatureIssueTypes { get; set; } = [];

  /// <summary>The name of the epic issue type (default <c>Epic</c>), for <see cref="EpicNameField"/> and <see cref="EpicLinkField"/>.</summary>
  public string EpicIssueType { get; set; } = "Epic";

  /// <summary>The id of the Epic Name field, e.g. <c>customfield_10104</c>, which Jira Software requires when an epic is created (REQ-jby9 AC5).</summary>
  public string? EpicNameField { get; set; }

  /// <summary>The id of the Epic Link field, e.g. <c>customfield_10101</c>: a new feature is linked to the first epic of its context (REQ-jby9 AC5).</summary>
  public string? EpicLinkField { get; set; }

  /// <summary>
  /// The id of the custom field holding acceptance criteria, e.g.
  /// <c>customfield_10200</c>, one criterion per line. Jira has no standard
  /// field for them; leave empty when the team does not keep them in Jira.
  /// Read by the sync, written when a new feature is created (REQ-jby9 AC5).
  /// </summary>
  public string? AcceptanceCriteriaField { get; set; }

  /// <summary>
  /// A JQL condition the ticket sync adds to <c>project = "KEY"</c> (REQ-jby9 AC2), e.g.
  /// <c>statusCategory != Done</c>. Empty: the whole project. No <c>ORDER BY</c>.
  /// </summary>
  public string? Jql { get; set; }

  /// <summary>
  /// Further fields of a new feature's issue (REQ-jby9 AC3): field id → the field's value as the JSON
  /// Jira's REST API takes, e.g. <c>"components": "[{\"name\":\"Backend\"}]"</c>.
  /// </summary>
  public Dictionary<string, string> FeatureFields { get; set; } = [];

  /// <summary>Further fields of the sub-tasks the factory creates, like <see cref="FeatureFields"/>.</summary>
  public Dictionary<string, string> SubTaskFields { get; set; } = [];

  /// <summary>The statuses the factory moves a ticket to (REQ-jby9 AC6).</summary>
  public JiraWorkflowOptions Workflow { get; set; } = new();

  /// <summary>Page size for searches (Jira's default is 50).</summary>
  public int PageSize { get; set; } = 100;

  /// <summary>The types a new feature can be created as: <see cref="FeatureIssueTypes"/>, or <see cref="FeatureIssueType"/> alone.</summary>
  public IReadOnlyList<string> FeatureTypes()
  {
    var listed = FeatureIssueTypes.Select(t => t.Trim()).Where(t => t.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    return listed.Count > 0 ? listed : [FeatureIssueType];
  }

  /// <summary>
  /// The problems of the settings above that can be seen without Jira, each naming its key; empty when
  /// there are none. Checked at start (REQ-jby9 AC2, AC3).
  /// </summary>
  public IReadOnlyList<string> Problems()
  {
    var problems = new List<string>();
    if (Jql is { } jql && OrderBy().IsMatch(jql))
    {
      problems.Add($"{Section}:Jql must not have an ORDER BY: the sync orders by key");
    }

    foreach (var (name, fields) in new[] { ("FeatureFields", FeatureFields), ("SubTaskFields", SubTaskFields) })
    {
      foreach (var (id, value) in fields)
      {
        if (OwnFields.Contains(id))
        {
          problems.Add($"{Section}:{name}:{id} is set by the factory itself");
        }
        else if (!IsJson(value))
        {
          problems.Add($"{Section}:{name}:{id} must be a JSON value, e.g. \"text\" in quotes, a number, [..] or {{..}}");
        }
      }
    }

    return problems;
  }

  private static bool IsJson(string value)
  {
    try
    {
      using var _ = JsonDocument.Parse(value);
      return true;
    }
    catch (JsonException)
    {
      return false;
    }
  }

  [GeneratedRegex(@"\border\s+by\b", RegexOptions.IgnoreCase)]
  private static partial Regex OrderBy();
}

/// <summary>
/// The <c>Factory:Jira:Workflow</c> section: the status a ticket moves to at each step of the factory's
/// work, by name (REQ-jby9 AC6). Empty: the factory moves nothing at that step.
/// </summary>
public sealed class JiraWorkflowOptions
{
  /// <summary>When the refinement's spec is approved, e.g. <c>Selected for Development</c>.</summary>
  public string? SpecApproved { get; set; }

  /// <summary>When a run that may change code starts, e.g. <c>In Progress</c>.</summary>
  public string? RunStarted { get; set; }

  /// <summary>When a run opened its pull request, e.g. <c>In Review</c>.</summary>
  public string? PullRequestOpened { get; set; }
}
