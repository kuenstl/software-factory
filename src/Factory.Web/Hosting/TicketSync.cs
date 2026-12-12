using Factory.Core;
using Factory.Core.Audit;
using Factory.Core.Domain;
using Factory.Core.Ports;
using Factory.Core.Secrets;
using Factory.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Factory.Web.Hosting;

/// <summary>
/// Copies the configured tracker project's issues into the local
/// <see cref="Ticket"/> snapshots (REQ-001 AC2). Reads only; the tracker stays the
/// source of truth, so a snapshot the tracker no longer lists is removed (REQ-039 AC12, ADR-0075).
/// </summary>
public sealed class TicketSync(
  IIssueTracker jira,
  IDbContextFactory<FactoryDbContext> contexts,
  IAuditLog audit,
  TimeProvider time,
  IOptions<FactoryOptions> options)
{
  public const string AuditAction = "tickets.sync";

  /// <summary>How the last sync ended; <c>null</c> before the first (REQ-031 AC5).</summary>
  public TicketSyncStatus? Last { get; private set; }

  /// <summary>
  /// Like <see cref="SyncAsync"/>, but a Jira that cannot be reached, answers with an error or does
  /// not answer within <paramref name="timeout"/>, and a token that is missing or cannot be read,
  /// leave the snapshots as they are and are reported in <see cref="Last"/> instead of thrown
  /// (REQ-031 AC5). Any other error is a bug and is thrown.
  /// </summary>
  /// <returns>Whether the sync succeeded.</returns>
  public async Task<bool> TrySyncAsync(string actor, TimeSpan? timeout = null, CancellationToken ct = default)
  {
    using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
    if (timeout is { } after)
    {
      limit.CancelAfter(after);
    }

    try
    {
      await SyncAsync(actor, limit.Token);
      return true;
    }
    catch (OperationCanceledException) when (!ct.IsCancellationRequested && limit.IsCancellationRequested)
    {
      return Failed($"Jira did not answer within {timeout!.Value.TotalSeconds:0.##} s");
    }
    catch (Exception e) when (!ct.IsCancellationRequested && IsJiraOrTokenProblem(e))
    {
      // The messages name the system, the status and the secret, never a token.
      return Failed(e.Message);
    }
  }

  /// <summary>What a sync may run into that is not the factory's fault.</summary>
  private static bool IsJiraOrTokenProblem(Exception e) =>
    e is ConnectorException or HttpRequestException or KeyNotFoundException
      or SecretNotFoundException or SecretUnreadableException
      // HttpClient's own timeout.
      or TaskCanceledException;

  private bool Failed(string error)
  {
    Last = new TicketSyncStatus(time.GetUtcNow(), null, error);
    return false;
  }

  /// <returns>The number of tickets synced.</returns>
  public async Task<int> SyncAsync(string actor, CancellationToken ct = default)
  {
    var projectKey = options.Value.TrackerProject;
    var issues = await jira.ListIssuesAsync(projectKey, ct);
    await using var db = await contexts.CreateDbContextAsync(ct);
    var existing = await db.Tickets.ToDictionaryAsync(t => t.Key, ct);
    var now = time.GetUtcNow();
    var tickets = issues.Where(i => i.IssueType != "Sub-task").ToList();
    foreach (var issue in tickets)
    {
      if (!existing.TryGetValue(issue.Key, out var ticket))
      {
        ticket = new Ticket { Key = issue.Key };
        db.Tickets.Add(ticket);
      }

      ticket.Summary = issue.Summary;
      ticket.Description = issue.Description;
      ticket.AcceptanceCriteria = issue.AcceptanceCriteria.ToList();
      ticket.IssueType = issue.IssueType;
      ticket.Status = issue.Status;
      ticket.SyncedAt = now;
    }

    // A demo ticket left in the database before ADR-0064, another tracker's or a deleted issue:
    // the tracker cannot take a comment or a sub-task for it, so it leaves the list (REQ-039 AC12).
    var listed = tickets.Select(i => i.Key).ToHashSet(StringComparer.Ordinal);
    db.Tickets.RemoveRange(existing.Values.Where(t => !listed.Contains(t.Key)));
    await db.SaveChangesAsync(ct);
    await audit.RecordAsync(actor, AuditAction, projectKey, $"{tickets.Count} tickets synced from {(options.Value.IssueTracker == IssueTrackerSystem.GitHubIssues ? "GitHub Issues" : "Jira")}", ct);
    Last = new TicketSyncStatus(now, tickets.Count, null);
    return tickets.Count;
  }
}

/// <summary>How a ticket sync ended: the number of tickets, or the error that stopped it.</summary>
public sealed record TicketSyncStatus(DateTimeOffset At, int? Tickets, string? Error);
