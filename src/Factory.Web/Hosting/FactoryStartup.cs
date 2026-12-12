using Factory.Core;
using Factory.Core.Audit;
using Factory.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Factory.Web.Hosting;

/// <summary>What runs once before the orchestrator serves requests.</summary>
public static class FactoryStartup
{
  /// <summary>The actor recorded in the audit log for work the orchestrator does itself.</summary>
  public const string SystemActor = "factory";

  /// <summary>
  /// Applies pending migrations, then syncs the tickets from Jira. A Jira that cannot be reached
  /// does not stop the start: the last snapshots stay and the health page names the cause (REQ-031 AC5).
  /// </summary>
  public static async Task InitializeFactoryAsync(this WebApplication app)
  {
    var contexts = app.Services.GetRequiredService<IDbContextFactory<FactoryDbContext>>();
    await using (var db = await contexts.CreateDbContextAsync())
    {
      await db.Database.MigrateAsync();
    }

    if (app.Services.GetRequiredService<LegacyDemoMove>().MovedTo is { } movedTo)
    {
      app.Logger.LogWarning("The demo's data from before ADR-0064 was in the real-mode database; it was moved to {File}", movedTo);
      await app.Services.GetRequiredService<IAuditLog>().RecordAsync(
        SystemActor, LegacyDemoDatabase.AuditAction, "factory.db", $"The demo's tickets, runs and audit entries moved to {movedTo}; real mode starts with an empty database");
    }

    var sync = app.Services.GetRequiredService<TicketSync>();
    var timeout = app.Services.GetRequiredService<IOptions<FactoryOptions>>().Value.StartupSyncTimeout;
    if (!await sync.TrySyncAsync(SystemActor, timeout))
    {
      app.Logger.LogWarning("Tickets could not be synced from the issue tracker at start: {Error}", sync.Last?.Error);
    }
  }
}
