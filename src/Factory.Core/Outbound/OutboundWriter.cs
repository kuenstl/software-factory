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
public sealed class OutboundWriter(IIssueTracker issues, ISourceControl sourceControl, IBuildServer buildServer, IAuditLog audit, SecretLeakCheck? leaks = null)
{
  // Vendor-neutral since REQ-039 (Jira or GitHub Issues); entries written before keep jira.* (append-only log).
  public const string TrackerComment = "issues.comment";
  public const string TrackerSubTask = "issues.subtask";
  public const string TrackerIssue = "issues.create";
  public const string BranchPush = "scm.push";
  public const string PullRequest = "scm.pull-request";
  public const string PullRequestComment = "scm.comment";
  public const string BuildTrigger = "build.trigger";
  public const string BuildCancel = "build.cancel";

  /// <summary>Comments on a ticket in Jira or on GitHub (REQ-039).</summary>
  public Task<IssueComment> AddTrackerCommentAsync(string actor, string issueKey, string body, CancellationToken ct = default) =>
    RecordAsync(actor, TrackerComment, issueKey, [body], () => issues.AddCommentAsync(issueKey, body, ct), c => $"comment {c.Id}", ct);

  /// <summary>Creates a Jira sub-task or a GitHub sub-issue.</summary>
  public Task<Issue> CreateTrackerSubTaskAsync(string actor, string parentKey, string summary, string description, CancellationToken ct = default) =>
    RecordAsync(actor, TrackerSubTask, parentKey, [summary, description], () => issues.CreateSubTaskAsync(parentKey, summary, description, ct), i => $"created {i.Key}: {i.Summary}", ct);

  /// <summary>Creates the issue of a new feature in Jira or on GitHub (REQ-037 AC8, REQ-039).</summary>
  public Task<Issue> CreateTrackerIssueAsync(string actor, string projectKey, string summary, string description, CancellationToken ct = default) =>
    RecordAsync(actor, TrackerIssue, projectKey, [summary, description], () => issues.CreateIssueAsync(projectKey, summary, description, ct), i => $"created {i.Key}: {i.Summary}", ct);

  /// <param name="baseCommit">The commit the patch was verified on; the pushed commit's parent (ADR-0018).</param>
  public Task<Branch> PushRepositoryBranchAsync(string actor, RepositoryRef repo, string branch, string baseBranch, string patch, string message, string? baseCommit = null, CancellationToken ct = default) =>
    RecordAsync(actor, BranchPush, $"{repo} {branch}", [patch, message], () => sourceControl.PushBranchAsync(repo, branch, baseBranch, patch, message, baseCommit, ct), b => $"commit {b.LatestCommit}" + (baseCommit is null ? "" : $" on {baseCommit}"), ct);

  public Task<PullRequest> OpenPullRequestAsync(string actor, RepositoryRef repo, NewPullRequest pullRequest, CancellationToken ct = default) =>
    RecordAsync(actor, PullRequest, $"{repo} {pullRequest.FromBranch}", [pullRequest.Title, pullRequest.Description], () => sourceControl.CreatePullRequestAsync(repo, pullRequest, ct), p => $"pull request #{p.Id}", ct);

  public Task<PullRequestComment> PostPullRequestCommentAsync(string actor, RepositoryRef repo, int pullRequestId, string text, CommentAnchor? anchor, CancellationToken ct = default) =>
    RecordAsync(actor, PullRequestComment, $"{repo} #{pullRequestId}", [text], () => sourceControl.AddPullRequestCommentAsync(repo, pullRequestId, text, anchor, ct), c => $"comment {c.Id}", ct);

  /// <summary>Queues a build on TeamCity or GitHub Actions. The audit names the password parameters, never their values.</summary>
  public Task<Build> QueueBuildAsync(string actor, string buildTypeId, string branch, IReadOnlyDictionary<string, string> parameters, IReadOnlyDictionary<string, string> passwords, CancellationToken ct = default) =>
    RecordAsync(actor, BuildTrigger, $"{buildTypeId} {branch}", [branch, .. parameters.Values], () => buildServer.TriggerBuildAsync(buildTypeId, branch, parameters, passwords, ct),
      b => $"build {b.Id}" + (passwords.Count == 0 ? "" : $"; password parameters: {string.Join(", ", passwords.Keys)}"), ct);

  /// <summary>Cancels a queued or running build the factory started (REQ-014 AC13).</summary>
  public Task StopBuildAsync(string actor, long buildId, string reason, CancellationToken ct = default) =>
    RecordAsync(actor, BuildCancel, $"build {buildId}", [reason], async () =>
    {
      await buildServer.CancelBuildAsync(buildId, reason, ct);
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
