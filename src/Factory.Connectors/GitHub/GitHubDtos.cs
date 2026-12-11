using System.Text.Json.Serialization;

namespace Factory.Connectors.GitHub;

// Wire shapes of the GitHub REST API, only the fields the factory reads (docs/api-notes.md).

internal sealed record GitHubCommitRef(string Sha);

internal sealed record GitHubBranch(string Name, GitHubCommitRef Commit);

internal sealed record GitHubUser(string? Login);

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

internal sealed record GitHubIssueType(string Name);

internal sealed record GitHubIssueDto(
  int Number,
  string Title,
  string? Body,
  string State,
  long Id = 0,
  GitHubIssueType? Type = null,
  [property: JsonPropertyName("parent_issue_url")] string? ParentIssueUrl = null,
  [property: JsonPropertyName("pull_request")] System.Text.Json.JsonElement? PullRequest = null)
{
  /// <summary>"GitHub's REST API considers every pull request an issue"; those carry a <c>pull_request</c> key.</summary>
  public bool IsPullRequest => PullRequest is { ValueKind: not System.Text.Json.JsonValueKind.Null and not System.Text.Json.JsonValueKind.Undefined };
}

internal sealed record GitHubNewIssue(
  string Title,
  string Body,
  string? Type = null,
  [property: JsonPropertyName("parent_issue_id")] long? ParentIssueId = null);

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
