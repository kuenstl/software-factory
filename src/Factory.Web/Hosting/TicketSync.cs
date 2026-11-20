using Factory.Core;
using Factory.Core.Audit;
using Factory.Core.Domain;
using Factory.Core.Ports;
using Factory.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Factory.Web.Hosting;

/// <summary>
/// Copies the configured Jira project's issues into the local
/// <see cref="Ticket"/> snapshots (REQ-001 AC2). Reads only; Jira stays the
/// source of truth.
/// </summary>
public sealed class TicketSync(
  IIssueTracker jira,
  IDbContextFactory<FactoryDbContext> contexts,
  IAuditLog audit,
  TimeProvider time,
  IOptions<FactoryOptions> options)
{
  public const string AuditAction = "tickets.sync";

  /// <returns>The number of tickets synced.</returns>
  public async Task<int> SyncAsync(string actor, CancellationToken ct = default)
  {
    var projectKey = options.Value.JiraProjectKey;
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
      ticket.Status = issue.Status;
      ticket.SyncedAt = now;
    }

    await db.SaveChangesAsync(ct);
    await audit.RecordAsync(actor, AuditAction, projectKey, $"{tickets.Count} tickets synced from Jira", ct);
    return tickets.Count;
  }
}
