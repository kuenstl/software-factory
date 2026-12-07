using Factory.Core.Audit;
using Factory.Core.Ports;
using Factory.Core.Secrets;

namespace Factory.Core.Outbound;

/// <summary>
/// The one place where the orchestrator writes to external systems (QUAL-006).
/// Every write is recorded in the audit log with the person it was done for;
/// a failed write is recorded too, then rethrown. No write sends the value of a guarded secret
/// (<see cref="SecretLeakCheck"/>, ADR-0018).
/// </summary>
public sealed class OutboundWriter(IIssueTracker jira, ISourceControl bitbucket, IBuildServer teamCity, IAuditLog audit, SecretLeakCheck? leaks = null)
{
  public const string JiraComment = "jira.comment";
  public const string JiraSubTask = "jira.subtask";
  public const string BranchPush = "bitbucket.push";
  public const string PullRequest = "bitbucket.pull-request";
  public const string PullRequestComment = "bitbucket.comment";
  public const string BuildTrigger = "teamcity.build";
  public const string BuildCancel = "teamcity.cancel";

  public Task<IssueComment> AddJiraCommentAsync(string actor, string issueKey, string body, CancellationToken ct = default) =>
    RecordAsync(actor, JiraComment, issueKey, [body], () => jira.AddCommentAsync(issueKey, body, ct), c => $"comment {c.Id}", ct);

  public Task<Issue> CreateJiraSubTaskAsync(string actor, string parentKey, string summary, string description, CancellationToken ct = default) =>
    RecordAsync(actor, JiraSubTask, parentKey, [summary, description], () => jira.CreateSubTaskAsync(parentKey, summary, description, ct), i => $"created {i.Key}: {i.Summary}", ct);

  /// <param name="baseCommit">The commit the patch was verified on; the pushed commit's parent (ADR-0018).</param>
  public Task<Branch> PushBitbucketBranchAsync(string actor, RepositoryRef repo, string branch, string baseBranch, string patch, string message, string? baseCommit = null, CancellationToken ct = default) =>
    RecordAsync(actor, BranchPush, $"{repo} {branch}", [patch, message], () => bitbucket.PushBranchAsync(repo, branch, baseBranch, patch, message, baseCommit, ct), b => $"commit {b.LatestCommit}" + (baseCommit is null ? "" : $" on {baseCommit}"), ct);

  public Task<PullRequest> CreateBitbucketPullRequestAsync(string actor, RepositoryRef repo, NewPullRequest pullRequest, CancellationToken ct = default) =>
    RecordAsync(actor, PullRequest, $"{repo} {pullRequest.FromBranch}", [pullRequest.Title, pullRequest.Description], () => bitbucket.CreatePullRequestAsync(repo, pullRequest, ct), p => $"pull request #{p.Id}", ct);

  public Task<PullRequestComment> AddBitbucketCommentAsync(string actor, RepositoryRef repo, int pullRequestId, string text, CommentAnchor? anchor, CancellationToken ct = default) =>
    RecordAsync(actor, PullRequestComment, $"{repo} #{pullRequestId}", [text], () => bitbucket.AddPullRequestCommentAsync(repo, pullRequestId, text, anchor, ct), c => $"comment {c.Id}", ct);

  /// <summary>Queues a TeamCity build. The audit names the password parameters, never their values.</summary>
  public Task<Build> TriggerTeamCityBuildAsync(string actor, string buildTypeId, string branch, IReadOnlyDictionary<string, string> parameters, IReadOnlyDictionary<string, string> passwords, CancellationToken ct = default) =>
    RecordAsync(actor, BuildTrigger, $"{buildTypeId} {branch}", [branch, .. parameters.Values], () => teamCity.TriggerBuildAsync(buildTypeId, branch, parameters, passwords, ct),
      b => $"build {b.Id}" + (passwords.Count == 0 ? "" : $"; password parameters: {string.Join(", ", passwords.Keys)}"), ct);

  /// <summary>Cancels a queued or running TeamCity build the factory started (REQ-014 AC13).</summary>
  public Task CancelTeamCityBuildAsync(string actor, long buildId, string reason, CancellationToken ct = default) =>
    RecordAsync(actor, BuildCancel, $"build {buildId}", [reason], async () =>
    {
      await teamCity.CancelBuildAsync(buildId, reason, ct);
      return buildId;
    }, _ => reason, ct);

  private async Task<T> RecordAsync<T>(string actor, string action, string target, IEnumerable<string?> outgoing, Func<Task<T>> write, Func<T, string> details, CancellationToken ct)
  {
    T result;
    try
    {
      if (leaks is not null)
      {
        await leaks.RequireNoneAsync(action, outgoing, ct);
      }

      result = await write();
    }
    catch (Exception e) when (e is not OperationCanceledException)
    {
      await audit.RecordAsync(actor, action + ".failed", target, e.Message, ct);
      throw;
    }

    await audit.RecordAsync(actor, action, target, details(result), ct);
    return result;
  }
}
