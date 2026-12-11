using System.Text.Json;
using System.Text.Json.Serialization;

namespace Factory.Connectors.Jira;

// Wire shapes of Jira DC REST API 2, only the fields the factory reads.
// Sources: Jira Software DC 11.2 OpenAPI spec and REST reference 9.12 (docs/api-notes/jira.md).

internal sealed record JiraSearchResult(int StartAt, int MaxResults, int Total, List<JiraIssue> Issues);

internal sealed record JiraIssue(string Id, string Key, JsonElement Fields);

internal sealed record JiraUser(string? Name, string? DisplayName);

internal sealed record JiraComment(string Id, JiraUser? Author, string? Body, string? Created);

internal sealed record JiraCommentPage(int StartAt, int MaxResults, int Total, List<JiraComment> Comments);

internal sealed record JiraCreatedIssue(string Id, string Key);

internal sealed record JiraCommentRequest(string Body);

internal sealed record JiraKeyRef(string Key);

internal sealed record JiraNameRef(string Name);

internal sealed record JiraSubTaskFields(
  JiraKeyRef Project,
  JiraKeyRef Parent,
  string Summary,
  string Description,
  [property: JsonPropertyName("issuetype")] JiraNameRef IssueType);

/// <summary>The fields of a new issue that is not a sub-task (REQ-037).</summary>
internal sealed record JiraIssueFields(
  JiraKeyRef Project,
  string Summary,
  string Description,
  [property: JsonPropertyName("issuetype")] JiraNameRef IssueType);

internal sealed record JiraCreateIssueRequest<TFields>(TFields Fields);
