using System.Text.Json;
using System.Text.Json.Serialization;

namespace Factory.Connectors.GitHub;

// Wire shapes of the GitHub REST API, only the fields the factory reads (docs/api-notes/github.md).

internal sealed record GitHubCommitRef(string Sha);

internal sealed record GitHubBranch(string Name, GitHubCommitRef Commit);

internal sealed record GitHubUser(string? Login);

internal sealed record GitHubRepository([property: JsonPropertyName("full_name")] string? FullName);

internal sealed record GitHubWorkflow(string? Name, string? Path, string? State);

internal sealed record GitHubPullRequestRef(string Ref, string Sha);

internal sealed record GitHubPullRequest(
  int Number,
  string Title,
  string? Body,
  string State,
  [property: JsonPropertyName("merged_at")] DateTimeOffset? MergedAt,
  GitHubPullRequestRef Head,
  [property: JsonPropertyName("base")] GitHubPullRequestRef Base,
  GitHubUser? User,
  [property: JsonPropertyName("created_at")] DateTimeOffset CreatedAt);

internal sealed record GitHubNewPullRequest(string Title, string Body, string Head, [property: JsonPropertyName("base")] string Base);

internal sealed record GitHubNewIssueComment(string Body);

internal sealed record GitHubNewReviewComment(
  string Body,
  [property: JsonPropertyName("commit_id")] string CommitId,
  string Path,
  int Line,
  string Side);

internal sealed record GitHubComment(long Id, string Body, GitHubUser? User, [property: JsonPropertyName("created_at")] DateTimeOffset CreatedAt);

internal sealed record GitHubIssueDto(int Number, string Title, string? Body, string State);

/// <summary>An issue as the issue tracker reads it (REQ-039): its id for <c>parent_issue_id</c>, type, labels and parent.</summary>
internal sealed record GitHubTrackedIssue(
  long Id,
  int Number,
  string Title,
  string? Body,
  string State,
  GitHubIssueType? Type,
  // The docs allow a label to be a string or an object with a name.
  List<JsonElement>? Labels,
  [property: JsonPropertyName("parent_issue_url")] string? ParentIssueUrl,
  [property: JsonPropertyName("pull_request")] JsonElement? PullRequest);

internal sealed record GitHubIssueType(string Name);

internal sealed record GitHubCreateIssue(
  string Title,
  string Body,
  [property: JsonPropertyName("parent_issue_id"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? ParentIssueId);

internal sealed record GitHubCommentRequest(string Body);

internal sealed record GitHubDispatch(string Ref, Dictionary<string, string> Inputs);

internal sealed record GitHubDispatchResult([property: JsonPropertyName("workflow_run_id")] long WorkflowRunId);

internal sealed record GitHubWorkflowRun(
  long Id,
  string? Status,
  string? Conclusion,
  [property: JsonPropertyName("head_branch")] string? HeadBranch,
  string? Path);

internal sealed record GitHubArtifact(long Id, string Name, bool Expired);

internal sealed record GitHubArtifacts([property: JsonPropertyName("total_count")] int TotalCount, List<GitHubArtifact> Artifacts);
