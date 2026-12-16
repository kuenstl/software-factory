using System.Collections.Concurrent;
using Factory.Core.Domain;
using Factory.Core.Execution;
using Microsoft.EntityFrameworkCore;

namespace Factory.Web.Hosting;

/// <summary>
/// A person stops a run from its page (REQ-006 AC13): a planned run never starts, a running run is cancelled where
/// it is, as a shutdown cancels it, and ends <see cref="RunStatus.Cancelled"/> with the person's name.
/// </summary>
public sealed partial class NightRunner
{
  // The runs in progress, each with what cancels it.
  private readonly ConcurrentDictionary<int, RunStop> _stops = new();

  /// <summary>What cancels one run in progress, and who asked for it.</summary>
  private sealed class RunStop(CancellationTokenSource source)
  {
    public CancellationTokenSource Source => source;

    /// <summary>The person who stopped the run; <c>null</c> while nobody did.</summary>
    public string? By { get; set; }
  }

  /// <summary>The summary of a run a person stopped while it ran.</summary>
  public static string StoppedBy(string user) => $"Stopped by {user} while the run was going.";

  /// <summary>The summary of a run a person stopped before it started.</summary>
  public static string NotStartedBy(string user) => $"Not started: {user} stopped the run.";

  /// <summary>
  /// Stops a planned or running run. A planned run ends here; a running run ends as soon as its pipeline notices the
  /// cancellation, so it may still be running when this returns. What the run already wrote (a pushed branch, a pull
  /// request) stays, as after a shutdown.
  /// </summary>
  /// <exception cref="KeyNotFoundException">No run has <paramref name="runId"/>.</exception>
  /// <exception cref="InvalidOperationException">The run has already ended.</exception>
  public async Task StopAsync(int runId, string user, CancellationToken ct = default)
  {
    string ticket;
    await using (var db = await contexts.CreateDbContextAsync(ct))
    {
      // One transaction with the status check, so the scheduler does not start the run in between (ADR-p72h).
      await using var transaction = await db.Database.BeginTransactionAsync(ct);
      var run = await db.Runs.Include(r => r.Result).SingleOrDefaultAsync(r => r.Id == runId, ct)
        ?? throw new KeyNotFoundException($"Run {runId} does not exist");
      ticket = run.TicketKey;
      if (run.Status == RunStatus.Planned)
      {
        var now = time.GetUtcNow();
        run.Status = RunStatus.Cancelled;
        run.FinishedAt = now;
        run.Result = new RunResult { Status = ExecutionStatus.Failed, Summary = NotStartedBy(user) };
        MarkRead(run, user, now);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        await audit.RecordAsync(user, "run.stop", $"run {runId}", $"stopped the planned run of {ticket}", CancellationToken.None);
        return;
      }

      if (run.Status != RunStatus.Running)
      {
        throw new InvalidOperationException($"Run {runId} has already ended ({run.Status}); there is nothing to stop");
      }
    }

    await audit.RecordAsync(user, "run.stop", $"run {runId}", $"stopped the running run of {ticket}", CancellationToken.None);
    if (_stops.TryGetValue(runId, out var stop))
    {
      stop.By ??= user;
      try
      {
        await stop.Source.CancelAsync();
      }
      catch (ObjectDisposedException)
      {
        // The run ended on its own just now; its end is kept.
      }

      return;
    }

    // Running in the database but not in this process: nothing to cancel, so its end is stored here.
    await EndStoppedAsync(runId, user);
  }

  // The person stopped it themselves, so its report does not wait on the overview (REQ-016 AC7).
  private async Task EndStoppedAsync(int runId, string user)
  {
    await FinishIfRunningAsync(runId, RunStatus.Cancelled, new RunResult { Status = ExecutionStatus.Failed, Summary = StoppedBy(user) });
    await UpdateAsync(
      runId,
      run =>
      {
        if (run.Status == RunStatus.Cancelled && run.ReportReadAt is null)
        {
          MarkRead(run, user, time.GetUtcNow());
        }
      },
      CancellationToken.None);
  }

  private static void MarkRead(Run run, string user, DateTimeOffset now)
  {
    run.ReportReadAt = now;
    run.ReportReadBy = user;
  }
}
