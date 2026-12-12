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

internal sealed record JiraStatusRef(string? Name);

internal sealed record JiraTransition(string Id, string? Name, JiraStatusRef? To);

/// <summary><c>GET /issue/{key}/transitions</c> (TransitionsMetaBean).</summary>
internal sealed record JiraTransitions(List<JiraTransition> Transitions);

internal sealed record JiraTransitionRef(string Id);

/// <summary>The body of <c>POST /issue/{key}/transitions</c> (IssueUpdateBean with only <c>transition.id</c>).</summary>
internal sealed record JiraTransitionRequest(JiraTransitionRef Transition);

/// <summary>
/// A page of the createmeta resources: <c>{start, size, last, total, values}</c> (REST reference 9.12).
/// UNVERIFIED: some versions are reported to send <c>isLast</c> instead of <c>last</c>; either ends the paging.
/// </summary>
internal sealed record JiraPage<T>(bool Last, bool? IsLast, int? Total, List<T> Values);

/// <summary>An issue type of <c>GET /issue/createmeta/{project}/issuetypes</c> (CreateMetaIssueTypeBean).</summary>
internal sealed record JiraCreateMetaIssueType(string Id, string? Name, bool Subtask);

/// <summary>A field of <c>GET /issue/createmeta/{project}/issuetypes/{id}</c> (FieldMetaBean).</summary>
internal sealed record JiraFieldMeta(string? FieldId, string? Name, bool Required, bool HasDefaultValue);
