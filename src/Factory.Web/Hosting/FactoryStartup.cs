using Factory.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Factory.Web.Hosting;

/// <summary>What runs once before the orchestrator serves requests.</summary>
public static class FactoryStartup
{
  /// <summary>The actor recorded in the audit log for work the orchestrator does itself.</summary>
  public const string SystemActor = "factory";

  /// <summary>
  /// Restricts the data folder to the service account (QUAL-010), applies pending migrations, then
  /// brings the source mirror and the tickets up to date. Jira or Bitbucket being down does not
  /// stop the start: the health page shows it and the next sync or night tries again.
  /// </summary>
  public static async Task InitializeFactoryAsync(this WebApplication app)
  {
    var options = app.Services.GetRequiredService<Microsoft.Extensions.Options.IOptions<Factory.Core.FactoryOptions>>().Value;
    var data = Path.GetFullPath(options.DataDirectory, app.Environment.ContentRootPath);
    Directory.CreateDirectory(data);
    Factory.Web.Secrets.FilePermissions.RestrictToOwner(data);

    var contexts = app.Services.GetRequiredService<IDbContextFactory<FactoryDbContext>>();
    await using (var db = await contexts.CreateDbContextAsync())
    {
      await db.Database.MigrateAsync();
    }

    var log = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(FactoryStartup));
    // Demo mode creates its mirror on the first run; production clones Bitbucket now, so agents can read it.
    if (options.Mode != Factory.Core.FactoryMode.Demo)
    {
      try
      {
        await app.Services.GetRequiredService<Factory.Core.Ports.ISourceMirror>().RefreshAsync(options.BaseBranch);
      }
      catch (Exception e)
      {
        log.LogError(e, "The source mirror could not be brought up to date");
      }
    }

    try
    {
      await app.Services.GetRequiredService<TicketSync>().SyncAsync(SystemActor);
    }
    catch (Exception e)
    {
      log.LogError(e, "The tickets could not be synced from Jira");
    }
  }
}
