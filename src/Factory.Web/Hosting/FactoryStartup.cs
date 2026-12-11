using Factory.Core;
using Factory.Core.Ports;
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

    var sync = app.Services.GetRequiredService<TicketSync>();
    var timeout = app.Services.GetRequiredService<IOptions<FactoryOptions>>().Value.StartupSyncTimeout;
    if (!await sync.TrySyncAsync(SystemActor, timeout))
    {
      app.Logger.LogWarning("Tickets could not be synced from {Tracker} at start: {Error}", app.Services.GetRequiredService<IssueProject>().TrackerName, sync.Last?.Error);
    }
  }
}
