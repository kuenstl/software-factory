namespace Factory.Core.Ports;

/// <summary>
/// Extension point: Jira Data Center as the factory needs it. Ported from
/// agent-pipeline's <c>IssueTracker</c> port (see docs/reuse-from-agent-pipeline.md).
/// Implementations: <c>InMemoryJira</c> (demo, tests), <c>JiraClient</c>, <c>GitHubIssueTracker</c>.
/// </summary>
public interface IIssueTracker
{
  /// <summary>Issues of one project in key order, without comments (<see cref="Issue.Comments"/> is empty).</summary>
  Task<IReadOnlyList<Issue>> ListIssuesAsync(string projectKey, CancellationToken ct = default);

  /// <summary>One issue with its comments, or <c>null</c> when it does not exist.</summary>
  Task<Issue?> GetIssueAsync(string key, CancellationToken ct = default);

  /// <summary>Outbound write: call only through the orchestrator's audited write path.</summary>
  /// <exception cref="KeyNotFoundException">The issue does not exist.</exception>
  Task<IssueComment> AddCommentAsync(string issueKey, string body, CancellationToken ct = default);

  /// <summary>Outbound write: creates a sub-task under <paramref name="parentKey"/>.</summary>
  Task<Issue> CreateSubTaskAsync(string parentKey, string summary, string description, CancellationToken ct = default);

  /// <summary>
  /// Outbound write: creates an issue that is not a sub-task in <paramref name="projectKey"/> (REQ-037 AC8):
  /// of <see cref="NewIssue.IssueType"/>, or the first of <see cref="FeatureIssueTypes"/> when it names none.
  /// </summary>
  /// <exception cref="ArgumentException">The issue type is not one of <see cref="FeatureIssueTypes"/>.</exception>
  Task<Issue> CreateIssueAsync(string projectKey, NewIssue issue, CancellationToken ct = default);

  /// <summary>
  /// The issue types a new feature can be created as, the default first (REQ-jby9 AC4). Empty for a
  /// tracker without issue types (GitHub Issues), whose new issues have none.
  /// </summary>
  IReadOnlyList<string> FeatureIssueTypes { get; }

  /// <summary>
  /// The status the team's workflow moves an issue to at <paramref name="workflowStep"/> (REQ-jby9 AC6), or
  /// <c>null</c> when the factory moves nothing then.
  /// </summary>
  string? StatusFor(WorkflowStep workflowStep);

  /// <summary>
  /// Outbound write: moves the issue to <paramref name="status"/> by the workflow transition that leads
  /// there; nothing happens when it is in that status already (REQ-jby9 AC6).
  /// </summary>
  /// <exception cref="KeyNotFoundException">The issue does not exist.</exception>
  /// <exception cref="InvalidOperationException">No transition from the issue's status leads to <paramref name="status"/>.</exception>
  Task TransitionAsync(string issueKey, string status, CancellationToken ct = default);
}

/// <summary>The points of the factory's work at which it can move a ticket in the team's workflow (REQ-jby9 AC6).</summary>
public enum WorkflowStep
{
  /// <summary>The refinement's spec was approved and written to the ticket.</summary>
  SpecApproved,

  /// <summary>A run that changes code started for the ticket.</summary>
  RunStarted,

  /// <summary>A run opened a pull request for the ticket.</summary>
  PullRequestOpened,
}

/// <summary>An issue the factory creates for a new feature (REQ-037 AC8, REQ-jby9).</summary>
/// <param name="Summary">The feature's name.</param>
/// <param name="Description">The idea and why.</param>
public sealed record NewIssue(string Summary, string Description)
{
  /// <summary>One of <see cref="IIssueTracker.FeatureIssueTypes"/>; <c>null</c> for the default.</summary>
  public string? IssueType { get; init; }

  /// <summary>The refined rules, one per line, for a tracker that keeps acceptance criteria in a field (REQ-jby9 AC5).</summary>
  public IReadOnlyList<string> AcceptanceCriteria { get; init; } = [];

  /// <summary>
  /// Issues the feature was refined with (its context); a tracker that links issues to an epic links the new
  /// issue to the first epic among them (REQ-jby9 AC5).
  /// </summary>
  public IReadOnlyList<string> RelatedIssues { get; init; } = [];
}

/// <summary>The subset of a Jira issue the factory reads.</summary>
/// <param name="AcceptanceCriteria">
/// Jira has no standard field for these; how a customer stores them (custom
/// field or a section of the description) is configured in milestone 2.
/// </param>
public sealed record Issue(
  string Key,
  string IssueType,
  string Summary,
  string Description,
  string Status,
  string? ParentKey,
  IReadOnlyList<string> AcceptanceCriteria,
  IReadOnlyList<IssueComment> Comments)
{
  /// <summary>
  /// Whether the tracker counts the issue as a sub-task (Jira's <c>issuetype.subtask</c>), whatever its type is
  /// called (REQ-jby9 AC1). Sub-tasks are not tickets.
  /// </summary>
  public bool IsSubTask { get; init; }
}

public sealed record IssueComment(string Id, string Author, string Body, DateTimeOffset Created);
