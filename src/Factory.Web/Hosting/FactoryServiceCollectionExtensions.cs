using Factory.Connectors.Fakes;
using Factory.Core;
using Factory.Core.Audit;
using Factory.Core.Execution;
using Factory.Core.Ports;
using Factory.Executors.Fake;
using Factory.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Factory.Web.Hosting;

/// <summary>Plain dependency injection for the orchestrator. Read this file to see what runs.</summary>
public static class FactoryServiceCollectionExtensions
{
  /// <summary>Options, persistence and the audit log: the same in every mode.</summary>
  public static IServiceCollection AddFactoryCore(this IServiceCollection services, IConfiguration configuration, string contentRoot)
  {
    var options = configuration.GetSection(FactoryOptions.Section).Get<FactoryOptions>() ?? new FactoryOptions();
    services.Configure<FactoryOptions>(configuration.GetSection(FactoryOptions.Section));
    services.AddSingleton(TimeProvider.System);

    var dataDirectory = Path.GetFullPath(options.DataDirectory, contentRoot);
    Directory.CreateDirectory(dataDirectory);
    var database = Path.Combine(dataDirectory, "factory.db");
    services.AddDbContextFactory<FactoryDbContext>(db => db.UseSqlite($"Data Source={database}"));
    services.AddSingleton<IAuditLog, EfAuditLog>();
    services.AddSingleton<TicketSync>();
    return services;
  }

  /// <summary>
  /// Demo mode (REQ-001): every external system is an in-memory fake and
  /// the only executor is the <see cref="FakeExecutor"/>.
  /// </summary>
  public static IServiceCollection AddFactoryDemo(this IServiceCollection services)
  {
    services.AddSingleton<IIssueTracker>(sp => DemoData.CreateJira(sp.GetRequiredService<TimeProvider>()));
    services.AddSingleton<ISourceControl>(sp => DemoData.CreateBitbucket(sp.GetRequiredService<TimeProvider>()));
    services.AddSingleton<IBuildServer>(_ => DemoData.CreateTeamCity());
    services.AddSingleton<IExecutor, FakeExecutor>();

    services.AddAuthentication(DemoAuthenticationHandler.SchemeName)
      .AddScheme<Microsoft.AspNetCore.Authentication.AuthenticationSchemeOptions, DemoAuthenticationHandler>(DemoAuthenticationHandler.SchemeName, null);
    return services;
  }
}
