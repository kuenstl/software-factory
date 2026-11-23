using Factory.Core.Audit;
using Factory.Core.Ports;

namespace Factory.Core.Outbound;

/// <summary>The providers' names, for the audit details (REQ-018 AC4).</summary>
public sealed record ProviderNames(string Tickets = "Jira", string Code = "Bitbucket", string Builds = "TeamCity", string Workflows = "GitHub Actions");

/// <summary>
/// The one place where the orchestrator writes to external systems (QUAL-006).
/// Every write is recorded in the audit log with the person it was done for, under a
/// system-neutral action with the provider in the details (REQ-018 AC4); a failed
/// write is recorded too, then rethrown.
/// </summary>
public sealed class OutboundWriter(
  IIssueTracker tickets,
  ISourceControl code,
  IBuildServer builds,
  ITicketBoard board,
  IWorkflowService workflows,
  IAuditLog audit,
  ProviderNames? names = null)
{
  public const string TicketComment = "ticket.comment";
  public const string TicketSubTask = "ticket.subtask";
  public const string TicketMove = "ticket.move";
  public const string BranchPush = "code.push";
  public const string PullRequest = "code.pull-request";
  public const string PullRequestComment = "code.comment";
  public const string BranchDelete = "code.delete-branch";
  public const string BuildTrigger = "build.trigger";
  public const string WorkflowDispatch = "workflow.dispatch";

  private readonly ProviderNames _names = names ?? new ProviderNames();

  public Task<IssueComment> CommentOnTicketAsync(string actor, string issueKey, string body, CancellationToken ct = default) =>
    RecordAsync(actor, TicketComment, issueKey, () => tickets.AddCommentAsync(issueKey, body, ct), c => $"{_names.Tickets}: comment {c.Id}", ct);

  public Task<Issue> CreateTicketSubTaskAsync(string actor, string parentKey, string summary, string description, CancellationToken ct = default) =>
    RecordAsync(actor, TicketSubTask, parentKey, () => tickets.CreateSubTaskAsync(parentKey, summary, description, ct), i => $"{_names.Tickets}: created {i.Key}: {i.Summary}", ct);

  /// <returns>The column the card moved to, or <c>null</c> when nothing moved (then nothing is audited).</returns>
  public async Task<string?> MoveTicketAsync(string actor, string issueKey, BoardStage stage, CancellationToken ct = default)
  {
    string? column = null;
    await RecordAsync(actor, TicketMove, issueKey, async () => column = await board.MoveAsync(issueKey, stage, ct), c => $"{_names.Tickets}: to {c} ({stage})", ct, skipWhen: c => c is null);
    return column;
  }

  public Task<Branch> PushCodeBranchAsync(string actor, RepositoryRef repo, string branch, string baseBranch, string patch, string message, CancellationToken ct = default) =>
    RecordAsync(actor, BranchPush, $"{repo} {branch}", () => code.PushBranchAsync(repo, branch, baseBranch, patch, message, ct), b => $"{_names.Code}: commit {b.LatestCommit}", ct);

  public Task<PullRequest> OpenPullRequestAsync(string actor, RepositoryRef repo, NewPullRequest pullRequest, CancellationToken ct = default) =>
    RecordAsync(actor, PullRequest, $"{repo} {pullRequest.FromBranch}", () => code.CreatePullRequestAsync(repo, pullRequest, ct), p => $"{_names.Code}: pull request #{p.Id}", ct);

  public Task<PullRequestComment> CommentOnPullRequestAsync(string actor, RepositoryRef repo, int pullRequestId, string text, CommentAnchor? anchor, CancellationToken ct = default) =>
    RecordAsync(actor, PullRequestComment, $"{repo} #{pullRequestId}", () => code.AddPullRequestCommentAsync(repo, pullRequestId, text, anchor, ct), c => $"{_names.Code}: comment {c.Id}", ct);

  /// <summary>Queues a build. The audit names the password parameters, never their values.</summary>
  public Task<Build> QueueBuildAsync(string actor, string buildTypeId, string branch, IReadOnlyDictionary<string, string> parameters, IReadOnlyDictionary<string, string> passwords, CancellationToken ct = default) =>
    RecordAsync(actor, BuildTrigger, $"{buildTypeId} {branch}", () => builds.TriggerBuildAsync(buildTypeId, branch, parameters, passwords, ct),
      b => $"{_names.Builds}: build {b.Id}" + (passwords.Count == 0 ? "" : $"; password parameters: {string.Join(", ", passwords.Keys)}"), ct);

  public Task PublishBundleBranchAsync(string actor, string branch, byte[] zip, CancellationToken ct = default) =>
    RecordAsync(actor, BranchPush, branch, async () => { await workflows.PublishBundleAsync(branch, zip, ct); return zip.Length; }, n => $"{_names.Workflows}: bundle, {n} bytes", ct);

  public Task DeleteBundleBranchAsync(string actor, string branch, CancellationToken ct = default) =>
    RecordAsync(actor, BranchDelete, branch, async () => { await workflows.DeleteBranchAsync(branch, ct); return branch; }, _ => _names.Workflows, ct);

  public Task<WorkflowRun> DispatchWorkflowAsync(string actor, string workflow, string reference, IReadOnlyDictionary<string, string> inputs, CancellationToken ct = default) =>
    RecordAsync(actor, WorkflowDispatch, $"{workflow} {reference}", () => workflows.DispatchAsync(workflow, reference, inputs, ct), r => $"{_names.Workflows}: run {r.Id}", ct);

  private async Task<T> RecordAsync<T>(string actor, string action, string target, Func<Task<T>> write, Func<T, string> details, CancellationToken ct, Func<T, bool>? skipWhen = null)
  {
    T result;
    try
    {
      result = await write();
    }
    catch (Exception e) when (e is not OperationCanceledException)
    {
      await audit.RecordAsync(actor, action + ".failed", target, e.Message, ct);
      throw;
    }

    if (skipWhen?.Invoke(result) != true)
    {
      await audit.RecordAsync(actor, action, target, details(result), ct);
    }

    return result;
  }
}
