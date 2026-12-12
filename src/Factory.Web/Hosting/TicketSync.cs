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

  // The start, the loop (REQ-031 AC7) and a test may sync at once; one at a time keeps the snapshots whole.
  private readonly SemaphoreSlim _gate = new(1, 1);

  /// <summary>How the last sync ended; <c>null</c> before the first (REQ-031 AC5).</summary>
  public TicketSyncStatus? Last { get; private set; }

  /// <summary>
  /// Like <see cref="SyncAsync"/>, but a Jira that cannot be reached, answers with an error or does
  /// not answer within <paramref name="timeout"/>, and a token that is missing or cannot be read,
  /// leave the snapshots as they are and are reported in <see cref="Last"/> instead of thrown
  /// (REQ-031 AC5). Any other error is a bug and is thrown.
  /// </summary>
  /// <returns>Whether the sync succeeded.</returns>
  /// <param name="auditUnchanged">
  /// Whether a sync that changes no snapshot is recorded in the audit log too. The sync at start
  /// records it; the sync while the backend runs records only what changed (REQ-031 AC7).
  /// </param>
  public async Task<bool> TrySyncAsync(string actor, TimeSpan? timeout = null, CancellationToken ct = default, bool auditUnchanged = true)
  {
    using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
    if (timeout is { } after)
    {
      limit.CancelAfter(after);
    }

    try
    {
      await SyncOneAtATimeAsync(actor, auditUnchanged, limit.Token);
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
  public Task<int> SyncAsync(string actor, CancellationToken ct = default) => SyncOneAtATimeAsync(actor, auditUnchanged: true, ct);

  private async Task<int> SyncOneAtATimeAsync(string actor, bool auditUnchanged, CancellationToken ct)
  {
    await _gate.WaitAsync(ct);
    try
    {
      return await SyncOnceAsync(actor, auditUnchanged, ct);
    }
    finally
    {
      _gate.Release();
    }
  }

  private async Task<int> SyncOnceAsync(string actor, bool auditUnchanged, CancellationToken ct)
  {
    var projectKey = options.Value.TrackerProject;
    var issues = await jira.ListIssuesAsync(projectKey, ct);
    await using var db = await contexts.CreateDbContextAsync(ct);
    var existing = await db.Tickets.ToDictionaryAsync(t => t.Key, ct);
    var now = time.GetUtcNow();
    var tickets = issues.Where(i => i.IssueType != "Sub-task").ToList();
    var changed = 0;
    foreach (var issue in tickets)
    {
      if (!existing.TryGetValue(issue.Key, out var ticket))
      {
        ticket = new Ticket { Key = issue.Key };
        db.Tickets.Add(ticket);
      }
      else if (IsUnchanged(ticket, issue))
      {
        // Written only when it changed, so a sync every minute does not reload the open pages (REQ-030).
        continue;
      }

      ticket.Summary = issue.Summary;
      ticket.Description = issue.Description;
      ticket.AcceptanceCriteria = issue.AcceptanceCriteria.ToList();
      ticket.IssueType = issue.IssueType;
      ticket.Status = issue.Status;
      ticket.SyncedAt = now;
      changed++;
    }

    // A demo ticket left in the database before ADR-0064, another tracker's or a deleted issue:
    // the tracker cannot take a comment or a sub-task for it, so it leaves the list (REQ-039 AC12).
    var listed = tickets.Select(i => i.Key).ToHashSet(StringComparer.Ordinal);
    var gone = existing.Values.Where(t => !listed.Contains(t.Key)).ToList();
    db.Tickets.RemoveRange(gone);
    changed += gone.Count;
    if (changed > 0)
    {
      await db.SaveChangesAsync(ct);
    }

    if (changed > 0 || auditUnchanged)
    {
      await audit.RecordAsync(actor, AuditAction, projectKey, $"{tickets.Count} tickets synced from {(options.Value.IssueTracker == IssueTrackerSystem.GitHubIssues ? "GitHub Issues" : "Jira")}", ct);
    }

    Last = new TicketSyncStatus(now, tickets.Count, null);
    return tickets.Count;
  }

  private static bool IsUnchanged(Ticket ticket, Issue issue) =>
    ticket.Summary == issue.Summary
    && ticket.Description == issue.Description
    && ticket.AcceptanceCriteria.SequenceEqual(issue.AcceptanceCriteria)
    && ticket.IssueType == issue.IssueType
    && ticket.Status == issue.Status;
}

/// <summary>
/// Syncs the tickets again every <see cref="FactoryOptions.TicketSyncInterval"/> while the backend
/// runs (REQ-031 AC7, ADR-0078), so an issue created in the tracker shows up without a restart.
/// A sync that fails keeps the snapshots and is shown on the health page, as at start (AC5).
/// </summary>
public sealed class TicketSyncLoop(TicketSync sync, IOptions<FactoryOptions> options, TimeProvider time, ILogger<TicketSyncLoop> log) : BackgroundService
{
  /// <summary>One sync, as the loop runs it; tests call it instead of waiting for the timer.</summary>
  public async Task TickAsync(CancellationToken ct = default)
  {
    // The start's timeout: a tracker that hangs must not hold the next tick back for long.
    if (!await sync.TrySyncAsync(FactoryStartup.SystemActor, options.Value.StartupSyncTimeout, ct, auditUnchanged: false))
    {
      log.LogWarning("Tickets could not be synced from the issue tracker: {Error}", sync.Last?.Error);
    }
  }

  protected override async Task ExecuteAsync(CancellationToken stoppingToken)
  {
    var interval = options.Value.TicketSyncInterval;
    if (interval <= TimeSpan.Zero)
    {
      return;
    }

    using var timer = new PeriodicTimer(interval, time);
    while (await timer.WaitForNextTickAsync(stoppingToken))
    {
      try
      {
        await TickAsync(stoppingToken);
      }
      catch (Exception e) when (e is not OperationCanceledException)
      {
        log.LogError(e, "The ticket sync failed");
      }
    }
  }
}

/// <summary>How a ticket sync ended: the number of tickets, or the error that stopped it.</summary>
public sealed record TicketSyncStatus(DateTimeOffset At, int? Tickets, string? Error);
