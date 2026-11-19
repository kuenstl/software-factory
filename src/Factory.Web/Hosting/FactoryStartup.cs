using Factory.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Factory.Web.Hosting;

/// <summary>What runs once before the orchestrator serves requests.</summary>
public static class FactoryStartup
{
  /// <summary>The actor recorded in the audit log for work the orchestrator does itself.</summary>
  public const string SystemActor = "factory";

  /// <summary>Applies pending migrations, then syncs the tickets from Jira.</summary>
  public static async Task InitializeFactoryAsync(this WebApplication app)
  {
    var contexts = app.Services.GetRequiredService<IDbContextFactory<FactoryDbContext>>();
    await using (var db = await contexts.CreateDbContextAsync())
    {
      await db.Database.MigrateAsync();
    }

    await app.Services.GetRequiredService<TicketSync>().SyncAsync(SystemActor);
  }
}
