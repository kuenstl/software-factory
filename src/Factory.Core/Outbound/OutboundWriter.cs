using Factory.Core.Audit;
using Factory.Core.Ports;

namespace Factory.Core.Outbound;

/// <summary>
/// The one place where the orchestrator writes to external systems (QUAL-006).
/// Every write is recorded in the audit log with the person it was done for;
/// a failed write is recorded too, then rethrown. Branch pushes, pull requests
/// and Bitbucket comments join here in milestones 6 and 7.
/// </summary>
public sealed class OutboundWriter(IIssueTracker jira, IAuditLog audit)
{
  public const string JiraComment = "jira.comment";
  public const string JiraSubTask = "jira.subtask";

  public Task<IssueComment> AddJiraCommentAsync(string actor, string issueKey, string body, CancellationToken ct = default) =>
    RecordAsync(actor, JiraComment, issueKey, () => jira.AddCommentAsync(issueKey, body, ct), c => $"comment {c.Id}", ct);

  public Task<Issue> CreateJiraSubTaskAsync(string actor, string parentKey, string summary, string description, CancellationToken ct = default) =>
    RecordAsync(actor, JiraSubTask, parentKey, () => jira.CreateSubTaskAsync(parentKey, summary, description, ct), i => $"created {i.Key}: {i.Summary}", ct);

  private async Task<T> RecordAsync<T>(string actor, string action, string target, Func<Task<T>> write, Func<T, string> details, CancellationToken ct)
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

    await audit.RecordAsync(actor, action, target, details(result), ct);
    return result;
  }
}
