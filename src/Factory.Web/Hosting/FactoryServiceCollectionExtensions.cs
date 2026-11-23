using Factory.Connectors.Bitbucket;
using Factory.Connectors.Fakes;
using Factory.Connectors.Http;
using Factory.Connectors.Jira;
using Factory.Connectors.TeamCity;
using Factory.Core;
using Factory.Core.Audit;
using Factory.Core.Bundles;
using Factory.Core.Configuration;
using Factory.Core.Outbound;
using Factory.Core.Refinement;
using Factory.Core.Review;
using Factory.Core.Execution;
using Factory.Core.Ports;
using Factory.Core.Secrets;
using Factory.Executors.Copilot;
using Factory.Executors.Fake;
using Factory.Executors.Verification;
using Factory.Core.Verification;
using Factory.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection.Extensions;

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

    // Factory configuration and context bundles (REQ-010, REQ-011).
    services.AddSingleton<IConfigVersionSource, GitConfigVersionSource>();
    services.AddSingleton<FactoryConfigLoader>();
    services.AddSingleton<FactoryConfigSource>();
    services.AddSingleton<AttentionSource>();
    services.AddSingleton<OutboundWriter>();
    services.AddSingleton<RefinementService>();
    var sourceRepository = Path.GetFullPath(options.SourceRepository, contentRoot);
    services.AddSingleton(new BundleStore(Path.Combine(dataDirectory, "bundles")));

    // The night (REQ-003..006, REQ-012, REQ-013): planner, runner, scheduler and verification.
    // Verification runs the agent's code on this machine (RISK-004).
    services.AddSingleton<RunPlanningService>();
    services.AddSingleton<NightRunner>();
    services.AddHostedService<NightScheduler>();
    services.AddSingleton<IVerifier>(_ => new GitVerifier(
      new StepBindingScenarioRunner(DemoThermostatBindings.Create(), TimeSpan.FromMinutes(5)), new NoMutationTesting(), TimeSpan.FromMinutes(10)));
    // The risk-based review (REQ-007): the Copilot reviewer when enabled, else the demo reviewer.
    services.AddSingleton<ReviewService>();
    services.AddSingleton<IPatchedFiles, GitPatchedFiles>();
    services.TryAddSingleton<ISourceMirror>(new DemoSourceMirror(sourceRepository, Path.Combine(dataDirectory, "mirror")));

    // The Copilot SDK executor (REQ-014), in any mode, when configured. It gets the secret
    // provider only for the Copilot token; it never sees Jira, Bitbucket or TeamCity tokens.
    var copilot = configuration.GetSection(CopilotSdkOptions.Section).Get<CopilotSdkOptions>() ?? new CopilotSdkOptions();
    if (copilot.Enabled)
    {
      services.AddSingleton<IRefinementAgent>(sp => new CopilotRefinementAgent(sp.GetRequiredService<IAgentRuntime>(), copilot, sourceRepository));
      services.AddSingleton(copilot);
      services.AddSingleton<IAgentRuntime, CopilotSdkRuntime>();
      services.AddSingleton<IExecutor, CopilotSdkExecutor>();
      services.AddSingleton<IHunkReviewer>(sp => new CopilotHunkReviewer(sp.GetRequiredService<IAgentRuntime>(), copilot, sourceRepository));
    }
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
    services.TryAddSingleton<IRefinementAgent, DemoRefinementAgent>();
    services.TryAddSingleton<IHunkReviewer, DemoHunkReviewer>();
    services.AddSingleton<ISecretProvider, EnvironmentSecretProvider>();

    services.AddAuthentication(DemoAuthenticationHandler.SchemeName)
      .AddScheme<Microsoft.AspNetCore.Authentication.AuthenticationSchemeOptions, DemoAuthenticationHandler>(DemoAuthenticationHandler.SchemeName, null);
    return services;
  }

  /// <summary>
  /// The real Jira DC, Bitbucket DC and TeamCity clients (REQ-015), configured
  /// from <c>Factory:Jira</c>, <c>Factory:Bitbucket</c> and <c>Factory:TeamCity</c>.
  /// Tokens come from the registered <see cref="ISecretProvider"/> through
  /// <see cref="BearerTokenHandler"/>; base URLs must be HTTPS.
  /// </summary>
  public static IServiceCollection AddFactoryConnectors(this IServiceCollection services, IConfiguration configuration)
  {
    var jira = Bind<JiraOptions>(configuration, JiraOptions.Section);
    var bitbucket = Bind<BitbucketOptions>(configuration, BitbucketOptions.Section);
    var teamCity = Bind<TeamCityOptions>(configuration, TeamCityOptions.Section);
    // Validated now, so a wrong or non-HTTPS URL stops the start instead of the first night run.
    var jiraUri = jira.BaseUri("Jira");
    var bitbucketUri = bitbucket.BaseUri("Bitbucket");
    var teamCityUri = teamCity.BaseUri("TeamCity");
    services.AddSingleton(jira);
    services.AddSingleton(bitbucket);
    services.AddSingleton(teamCity);
    services.AddSingleton<IGitPusher, GitCliPusher>();

    services.AddHttpClient<JiraClient>(http => http.BaseAddress = jiraUri)
      .AddHttpMessageHandler(sp => new BearerTokenHandler(sp.GetRequiredService<ISecretProvider>(), jira.TokenSecret))
      .RedactLoggedHeaders(_ => true);
    services.AddHttpClient<BitbucketClient>(http => http.BaseAddress = bitbucketUri)
      .AddHttpMessageHandler(sp => new BearerTokenHandler(sp.GetRequiredService<ISecretProvider>(), bitbucket.TokenSecret))
      .RedactLoggedHeaders(_ => true);
    services.AddHttpClient<TeamCityClient>(http => http.BaseAddress = teamCityUri)
      .AddHttpMessageHandler(sp => new BearerTokenHandler(sp.GetRequiredService<ISecretProvider>(), teamCity.TokenSecret))
      .RedactLoggedHeaders(_ => true);

    services.AddTransient<IIssueTracker>(sp => sp.GetRequiredService<JiraClient>());
    services.AddTransient<ISourceControl>(sp => sp.GetRequiredService<BitbucketClient>());
    services.AddTransient<IBuildServer>(sp => sp.GetRequiredService<TeamCityClient>());
    return services;
  }

  private static T Bind<T>(IConfiguration configuration, string section)
    where T : new() =>
    configuration.GetSection(section).Get<T>() ?? new T();
}
