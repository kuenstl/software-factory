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
public sealed class OutboundWriter(IIssueTracker jira, ISourceControl sourceControl, IBuildServer buildServer, IAuditLog audit, SecretLeakCheck? leaks = null)
{
  public const string JiraComment = "jira.comment";
  public const string JiraSubTask = "jira.subtask";
  public const string JiraIssue = "jira.issue";
  public const string JiraTransition = "jira.transition";
  public const string BranchPush = "scm.push";
  public const string PullRequest = "scm.pull-request";
  public const string PullRequestComment = "scm.comment";
  public const string BuildTrigger = "build.trigger";
  public const string BuildCancel = "build.cancel";

  public Task<IssueComment> AddJiraCommentAsync(string actor, string issueKey, string body, CancellationToken ct = default) =>
    RecordAsync(actor, JiraComment, issueKey, [body], () => jira.AddCommentAsync(issueKey, body, ct), c => $"comment {c.Id}", ct);

  public Task<Issue> CreateJiraSubTaskAsync(string actor, string parentKey, string summary, string description, CancellationToken ct = default) =>
    RecordAsync(actor, JiraSubTask, parentKey, [summary, description], () => jira.CreateSubTaskAsync(parentKey, summary, description, ct), i => $"created {i.Key}: {i.Summary}", ct);

  /// <summary>Creates the Jira issue of a new feature (REQ-037 AC8).</summary>
  public Task<Issue> CreateJiraIssueAsync(string actor, string projectKey, NewIssue issue, CancellationToken ct = default) =>
    RecordAsync(actor, JiraIssue, projectKey, [issue.Summary, issue.Description, .. issue.AcceptanceCriteria], () => jira.CreateIssueAsync(projectKey, issue, ct), i => $"created {i.Key} ({i.IssueType}): {i.Summary}", ct);

  /// <summary>
  /// Moves the ticket to the status the tracker names for <paramref name="step"/> (REQ-jby9 AC6). A step without
  /// a status writes nothing and is not audited.
  /// </summary>
  /// <returns>The status moved to, or <c>null</c> when the step has none.</returns>
  public async Task<string?> MoveJiraIssueAsync(string actor, string issueKey, WorkflowStep step, CancellationToken ct = default)
  {
    if (jira.StatusFor(step) is not { } status)
    {
      return null;
    }

    return await RecordAsync(actor, JiraTransition, issueKey, [status], async () =>
    {
      await jira.TransitionAsync(issueKey, status, ct);
      return status;
    }, s => $"{step}: moved to {s}", ct);
  }

  /// <param name="baseCommit">The commit the patch was verified on; the pushed commit's parent (ADR-0018).</param>
  /// <param name="files">The acceptance scenarios and step definitions as a second commit (REQ-qj87 AC8); checked for secrets like the patch.</param>
  public Task<Branch> PushRepositoryBranchAsync(string actor, RepositoryRef repo, string branch, string baseBranch, string patch, string message, string? baseCommit = null, FilesCommit? files = null, CancellationToken ct = default) =>
    RecordAsync(actor, BranchPush, $"{repo} {branch}", [patch, message, .. files is null ? [] : files.Files.Select(f => f.Content).Prepend(files.Message)],
      () => sourceControl.PushBranchAsync(repo, branch, baseBranch, patch, message, baseCommit, files, ct),
      b => $"commit {b.LatestCommit}" + (baseCommit is null ? "" : $" on {baseCommit}") + (files is { Files.Count: > 0 } ? $", with {files.Files.Count} acceptance files" : ""), ct);

  /// <summary>Adds one commit on top of <paramref name="expectedHead"/> to an existing branch, a review fix (REQ-nj7d AC5, ADR-wkm7).</summary>
  public Task<Branch> PushCommitAsync(string actor, RepositoryRef repo, string branch, string expectedHead, string patch, string message, CancellationToken ct = default) =>
    RecordAsync(actor, BranchPush, $"{repo} {branch}", [patch, message], () => sourceControl.PushCommitAsync(repo, branch, expectedHead, patch, message, ct), b => $"commit {b.LatestCommit} on {expectedHead}", ct);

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
