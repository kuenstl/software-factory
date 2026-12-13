using Factory.Core;
using Factory.Core.Domain;
using Factory.Core.Refinement;
using Factory.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Factory.Web.Hosting;

/// <summary>
/// Checks drafts against today's code on its own (REQ-002 AC35, ADR-mj3n). Once the refinements have
/// been quiet for <see cref="ScenarioOptions.AutoCheckQuietSeconds"/>, it starts a check of every draft
/// with hidden scenarios that has no current check, none in progress and no automatic check of the
/// same hidden scenarios before, and cancels a running check of older hidden scenarios. Off unless
/// <see cref="ScenarioOptions.AutoCheckIn"/> says otherwise.
/// </summary>
public sealed class AutomaticScenarioChecks(
  ChangeFeed feed,
  IDbContextFactory<FactoryDbContext> contexts,
  RefinementService refinements,
  ScenarioCheckRuns runs,
  IOptions<FactoryOptions> options,
  TimeProvider time,
  ILogger<AutomaticScenarioChecks> logger) : BackgroundService
{
  private readonly Lock _gate = new();

  /// <summary>The hidden scenarios each refinement was last checked for automatically, by their hash.</summary>
  private readonly Dictionary<int, string> _tried = [];

  /// <summary>Whether the automatic check is on.</summary>
  public bool Enabled => options.Value.Scenarios.AutoCheckIn(options.Value.Mode);

  protected override async Task ExecuteAsync(CancellationToken stoppingToken)
  {
    if (!Enabled)
    {
      return;
    }

    var quiet = TimeSpan.FromSeconds(Math.Max(1, options.Value.Scenarios.AutoCheckQuietSeconds));
    using var changes = feed.Subscribe();

    // Drafts left from before a restart are looked at once the backend has been quiet as well.
    var dueAt = time.GetUtcNow() + quiet;
    var due = true;
    await foreach (var batch in changes.ReadAllAsync(quiet, stoppingToken))
    {
      var now = time.GetUtcNow();
      if (batch.Contains("refinements"))
      {
        due = true;
        dueAt = now + quiet;
        continue;
      }

      if (!due || now < dueAt)
      {
        continue;
      }

      due = false;
      try
      {
        await ScanAsync(stoppingToken);
      }
      catch (Exception e) when (e is not OperationCanceledException)
      {
        logger.LogWarning(e, "Looking for drafts to check against today's code failed");
      }
    }
  }

  /// <summary>
  /// Starts the checks that are due and returns them without waiting; each ends without throwing.
  /// Cancels a running check whose hidden scenarios changed since it started.
  /// </summary>
  public async Task<IReadOnlyList<Task>> ScanAsync(CancellationToken ct = default)
  {
    List<Refinement> drafts;
    await using (var db = await contexts.CreateDbContextAsync(ct))
    {
      drafts = await db.Refinements.AsNoTracking().Where(r => r.State == RefinementState.Drafted).ToListAsync(ct);
    }

    var started = new List<Task>();
    foreach (var draft in drafts.Where(d => d.HiddenScenarios.Count > 0 && ScenarioChecks.Current(d) is null))
    {
      var hash = ScenarioChecks.Hash(draft.HiddenScenarios);
      if (runs.Of(draft.Id) is { } running)
      {
        if (running.ScenariosHash != hash)
        {
          runs.Cancel(draft.Id);
        }

        continue;
      }

      lock (_gate)
      {
        if (_tried.GetValueOrDefault(draft.Id) == hash)
        {
          continue;
        }

        _tried[draft.Id] = hash;
      }

      started.Add(CheckAsync(draft.Id, ct));
    }

    return started;
  }

  private async Task CheckAsync(int id, CancellationToken ct)
  {
    try
    {
      await refinements.CheckScenariosAsync(id, FactoryStartup.SystemActor, ct, automatic: true);
    }
    catch (RefinementRefusedException e)
    {
      if (logger.IsEnabled(LogLevel.Information))
      {
        logger.LogInformation("The automatic check of refinement {Id} stopped: {Reason}", id, e.Message);
      }
    }
    catch (OperationCanceledException) when (ct.IsCancellationRequested)
    {
      // The backend stops.
    }
    catch (Exception e)
    {
      logger.LogWarning(e, "The automatic check of refinement {Id} failed", id);
    }
  }
}
