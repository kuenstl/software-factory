using Factory.Core;

namespace Factory.Core.Ports;

/// <summary>
/// Extension point: Jira Data Center as the factory needs it. Ported from
/// agent-pipeline's <c>IssueTracker</c> port (see docs/reuse-from-agent-pipeline.md).
/// Implementations: <c>InMemoryJira</c> (demo, tests); the REST client arrives in milestone 2.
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
  /// Outbound write: creates an issue of the configured feature type (e.g. <c>Story</c>) in
  /// <paramref name="projectKey"/> (REQ-037 AC8).
  /// </summary>
  Task<Issue> CreateIssueAsync(string projectKey, string summary, string description, CancellationToken ct = default);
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
  IReadOnlyList<IssueComment> Comments);

public sealed record IssueComment(string Id, string Author, string Body, DateTimeOffset Created);

/// <summary>
/// Where the tickets come from and where a new feature is created (REQ-039): the Jira project key, or
/// the key prefix of the GitHub repository's issues (<c>flow</c> in <c>flow-42</c>). Registered by the wiring.
/// </summary>
public sealed record IssueProject(IssueTrackerSystem System, string Key)
{
  /// <summary>The tracker's name for messages and the UI: <c>Jira</c> or <c>GitHub</c>.</summary>
  public string TrackerName => System == IssueTrackerSystem.GitHub ? "GitHub" : "Jira";
}
