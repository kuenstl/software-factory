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
  /// syncs the demo tickets. Outside demo mode <see cref="StartupSync"/> does the slow part after the
  /// host has started.
  /// </summary>
  public static async Task InitializeFactoryAsync(this WebApplication app)
  {
    var options = app.Services.GetRequiredService<Microsoft.Extensions.Options.IOptions<Factory.Core.FactoryOptions>>().Value;
    var data = Path.GetFullPath(options.DataDirectory, app.Environment.ContentRootPath);
    Directory.CreateDirectory(data);
    var log = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(FactoryStartup));
    if (Factory.Web.Secrets.FilePermissions.TryRestrictToOwner(data, ProductionHosting.AccessAccounts(app.Configuration)) is { } problem)
    {
      log.LogWarning("{Problem}", problem);
    }

    var contexts = app.Services.GetRequiredService<IDbContextFactory<FactoryDbContext>>();
    await using (var db = await contexts.CreateDbContextAsync())
    {
      await db.Database.MigrateAsync();
    }

    // Production syncs in the background (StartupSync): a first clone or a hanging Jira must not keep
    // the Windows service from reporting that it runs. Demo mode's fakes answer at once.
    if (options.Mode == Factory.Core.FactoryMode.Demo)
    {
      await app.Services.GetRequiredService<TicketSync>().SyncAsync(SystemActor);
    }
  }
}

/// <summary>
/// Outside demo mode, after the host has started: brings the source mirror up to date (a first
/// clone may take minutes) and syncs the tickets from Jira. Failures are logged; the health page
/// shows the state, and the next sync or night tries again.
/// </summary>
public sealed class StartupSync(Factory.Core.Ports.ISourceMirror mirror, TicketSync tickets, Microsoft.Extensions.Options.IOptions<Factory.Core.FactoryOptions> options, ILogger<StartupSync> log) : BackgroundService
{
  protected override async Task ExecuteAsync(CancellationToken stoppingToken)
  {
    await Task.Yield(); // let the host finish starting first
    try
    {
      await mirror.RefreshAsync(options.Value.BaseBranch, stoppingToken);
    }
    catch (Exception e) when (e is not OperationCanceledException)
    {
      log.LogError(e, "The source mirror could not be brought up to date");
    }

    try
    {
      await tickets.SyncAsync(FactoryStartup.SystemActor, stoppingToken);
    }
    catch (Exception e) when (e is not OperationCanceledException)
    {
      log.LogError(e, "The tickets could not be synced from Jira");
    }
  }
}
