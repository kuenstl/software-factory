using Factory.Connectors.Bitbucket;
using Factory.Connectors.Fakes;
using Factory.Connectors.Git;
using Factory.Connectors.GitHub;
using Factory.Connectors.Http;
using Factory.Connectors.Jira;
using Factory.Connectors.TeamCity;
using Factory.Core;
using Factory.Core.Audit;
using Factory.Core.Bundles;
using Factory.Core.Configuration;
using Factory.Core.Execution;
using Factory.Core.Outbound;
using Factory.Core.Ports;
using Factory.Core.Refinement;
using Factory.Core.Review;
using Factory.Core.Secrets;
using Factory.Core.Verification;
using Factory.Executors.Copilot;
using Factory.Executors.Fake;
using Factory.Executors.TeamCity;
using Factory.Executors.Verification;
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
    // Every save is announced to the open pages (REQ-030, ADR-0032).
    services.AddSingleton<ChangeFeed>();
    services.AddSingleton<ChangeFeedInterceptor>();
    services.AddDbContextFactory<FactoryDbContext>((provider, db) => db
      .UseSqlite($"Data Source={database}")
      .AddInterceptors(provider.GetRequiredService<ChangeFeedInterceptor>()));
    services.AddSingleton<IAuditLog, EfAuditLog>();
    // The store of the orchestrator's tokens (QUAL-005, ADR-0030); demo mode wraps it in DemoSecretProvider.
    services.AddSingleton(new SecretStoreProvider(options.Secrets == SecretStore.Protected
      ? ProtectedSecretStore.Open(dataDirectory)
      : new EnvironmentSecretProvider()));
    services.AddSingleton<TicketSync>();

    // Factory configuration and context bundles (REQ-010, REQ-011).
    services.AddSingleton<IConfigVersionSource, GitConfigVersionSource>();
    services.AddSingleton<FactoryConfigLoader>();
    services.AddSingleton<FactoryConfigSource>();
    services.AddSingleton<AttentionSource>();
    services.AddSingleton<OutboundWriter>();
    // No outbound write may carry one of the factory's own tokens (ADR-0018); each mode adds the names it uses.
    services.AddSingleton<SecretLeakCheck>();
    services.AddSingleton<RefinementService>();
    // The mirror is always <DataDirectory>/mirror (REQ-021). Demo mode fills it from
    // SourceRepository; otherwise it is fetched from Bitbucket or GitHub and the agents read it.
    var mirrorFolder = new SourceMirrorFolder(Path.Combine(dataDirectory, "mirror"));
    services.AddSingleton(mirrorFolder);
    var sourceRepository = options.Mode == FactoryMode.Demo ? Path.GetFullPath(options.SourceRepository, contentRoot) : mirrorFolder.Path;
    services.AddSingleton(new BundleStore(Path.Combine(dataDirectory, "bundles")));
    services.AddSingleton<BundleLinks>();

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
    services.TryAddSingleton<ISourceMirror>(new DemoSourceMirror(sourceRepository, mirrorFolder.Path));

    // The Copilot SDK executor (REQ-014), in any mode, when configured. It gets the secret
    // provider only for the Copilot token; it never sees Jira, Bitbucket or TeamCity tokens.
    var copilot = configuration.GetSection(CopilotSdkOptions.Section).Get<CopilotSdkOptions>() ?? new CopilotSdkOptions();
    if (copilot.Enabled)
    {
      services.AddSingleton(new GuardedSecret(copilot.TokenSecret));
      services.AddSingleton<IRefinementAgent>(sp => new CopilotRefinementAgent(sp.GetRequiredService<IAgentRuntime>(), copilot, sourceRepository));
      services.AddSingleton(copilot);
      services.AddSingleton<IAgentRuntime, CopilotSdkRuntime>();
      services.AddSingleton<IExecutor, CopilotSdkExecutor>();
      services.AddSingleton<IHunkReviewer>(sp => new CopilotHunkReviewer(sp.GetRequiredService<IAgentRuntime>(), copilot, sourceRepository));
    }
    return services;
  }

  /// <summary>
  /// Demo mode (REQ-001): every external system is an in-memory fake; the executors are the
  /// <see cref="FakeExecutor"/> and the TeamCityExecutor against the fake TeamCity.
  /// </summary>
  public static IServiceCollection AddFactoryDemo(this IServiceCollection services)
  {
    services.AddSingleton<IIssueTracker>(sp => DemoData.CreateJira(sp.GetRequiredService<TimeProvider>()));
    services.AddSingleton<ISourceControl>(sp => DemoData.CreateBitbucket(sp.GetRequiredService<TimeProvider>()));
    // The demo TeamCity runs AI builds with a simulated agent that redeems the one-time bundle link (REQ-014).
    services.AddSingleton<IBuildServer>(sp =>
    {
      var teamCity = DemoData.CreateTeamCity();
      var agent = new DemoTeamCityAgent(sp.GetRequiredService<BundleLinks>());
      teamCity.Agent = async (build, parameters, passwords, ct) =>
      {
        var (succeeded, artifacts) = await agent.RunAsync(parameters, passwords.Keys.ToList(), ct);
        return new SimulatedBuildResult(succeeded, artifacts);
      };
      return teamCity;
    });
    services.AddSingleton<IExecutor, FakeExecutor>();
    services.TryAddSingleton<IRefinementAgent, DemoRefinementAgent>();
    services.TryAddSingleton<IHunkReviewer, DemoHunkReviewer>();
    services.AddSingleton<ISecretProvider>(sp => new DemoSecretProvider(sp.GetRequiredService<SecretStoreProvider>().Store));
    services.AddTeamCityExecutor(new TeamCityExecutorOptions { Enabled = true, PollInterval = TimeSpan.FromSeconds(2) });
    return services;
  }

  /// <summary>
  /// Laptop hosting in demo mode (REQ-001 AC3): every request from this machine is signed in as the
  /// fixed dev user. Desktop hosting signs in with its token instead (<c>DesktopHosting</c>).
  /// </summary>
  public static IServiceCollection AddDemoSignIn(this IServiceCollection services)
  {
    services.AddAuthentication(DemoAuthenticationHandler.SchemeName)
      .AddScheme<Microsoft.AspNetCore.Authentication.AuthenticationSchemeOptions, DemoAuthenticationHandler>(DemoAuthenticationHandler.SchemeName, null);
    return services;
  }

  /// <summary>
  /// The real Jira DC and TeamCity clients (REQ-015) and the source control client that
  /// <c>Factory:SourceControl</c> names: Bitbucket DC (<c>Factory:Bitbucket</c>) or GitHub
  /// (<c>Factory:GitHub</c>, REQ-031). Tokens come from the registered <see cref="ISecretProvider"/>
  /// through <see cref="BearerTokenHandler"/>; base URLs must be HTTPS.
  /// </summary>
  public static IServiceCollection AddFactoryConnectors(this IServiceCollection services, IConfiguration configuration)
  {
    var jira = Bind<JiraOptions>(configuration, JiraOptions.Section);
    var teamCity = Bind<TeamCityOptions>(configuration, TeamCityOptions.Section);
    // Validated now, so a wrong or non-HTTPS URL stops the start instead of the first night run.
    var jiraUri = jira.BaseUri("Jira");
    var teamCityUri = teamCity.BaseUri("TeamCity");
    services.AddSingleton(jira);
    services.AddSingleton(teamCity);
    services.AddSingleton(new GuardedSecret(jira.TokenSecret));
    services.AddSingleton(new GuardedSecret(teamCity.TokenSecret));

    var factory = Bind<FactoryOptions>(configuration, FactoryOptions.Section);
    var repo = new RepositoryRef(factory.BitbucketProjectKey, factory.BitbucketRepositorySlug);
    switch (factory.SourceControl)
    {
      case SourceControlSystem.GitHub:
        AddGitHub(services, Bind<GitHubOptions>(configuration, GitHubOptions.Section), repo);
        break;
      default:
        AddBitbucket(services, Bind<BitbucketOptions>(configuration, BitbucketOptions.Section), repo);
        break;
    }

    services.AddHttpClient<JiraClient>(http => http.BaseAddress = jiraUri)
      .AddHttpMessageHandler(sp => new BearerTokenHandler(sp.GetRequiredService<ISecretProvider>(), jira.TokenSecret))
      .RedactLoggedHeaders(_ => true);
    services.AddHttpClient<TeamCityClient>(http => http.BaseAddress = teamCityUri)
      .AddHttpMessageHandler(sp => new BearerTokenHandler(sp.GetRequiredService<ISecretProvider>(), teamCity.TokenSecret))
      .RedactLoggedHeaders(_ => true);

    services.AddTransient<IIssueTracker>(sp => sp.GetRequiredService<JiraClient>());
    services.AddTransient<IBuildServer>(sp => sp.GetRequiredService<TeamCityClient>());
    services.AddTeamCityExecutor(Bind<TeamCityExecutorOptions>(configuration, TeamCityExecutorOptions.Section));
    return services;
  }

  private static void AddBitbucket(IServiceCollection services, BitbucketOptions bitbucket, RepositoryRef repo)
  {
    var baseUri = bitbucket.BaseUri("Bitbucket");
    services.AddSingleton(bitbucket);
    services.AddSingleton(new GuardedSecret(bitbucket.TokenSecret));
    services.AddSingleton<IGitPusher>(new GitCliPusher(bitbucket));
    services.AddHttpClient<BitbucketClient>(http => http.BaseAddress = baseUri)
      .AddHttpMessageHandler(sp => new BearerTokenHandler(sp.GetRequiredService<ISecretProvider>(), bitbucket.TokenSecret))
      .RedactLoggedHeaders(_ => true);
    services.AddTransient<ISourceControl>(sp => sp.GetRequiredService<BitbucketClient>());
    // The source mirror fetches with the orchestrator's token (REQ-021, ADR-0023).
    services.Replace(ServiceDescriptor.Singleton<ISourceMirror>(sp => new GitSourceMirror(
      sp.GetRequiredService<BitbucketClient>().CloneUrl(repo), sp.GetRequiredService<SourceMirrorFolder>().Path,
      sp.GetRequiredService<ISecretProvider>(), bitbucket, BitbucketClient.SystemName)));
  }

  private static void AddGitHub(IServiceCollection services, GitHubOptions github, RepositoryRef repo)
  {
    var baseUri = github.BaseUri("GitHub");
    github.GitUri();
    services.AddSingleton(github);
    services.AddSingleton(new GuardedSecret(github.TokenSecret));
    services.AddSingleton<IGitPusher>(new GitCliPusher(github));
    services.AddHttpClient<GitHubClient>(http => http.BaseAddress = baseUri)
      .AddHttpMessageHandler(sp => new BearerTokenHandler(sp.GetRequiredService<ISecretProvider>(), github.TokenSecret))
      .RedactLoggedHeaders(_ => true);
    services.AddTransient<ISourceControl>(sp => sp.GetRequiredService<GitHubClient>());
    services.Replace(ServiceDescriptor.Singleton<ISourceMirror>(sp => new GitSourceMirror(
      sp.GetRequiredService<GitHubClient>().CloneUrl(repo), sp.GetRequiredService<SourceMirrorFolder>().Path,
      sp.GetRequiredService<ISecretProvider>(), github, GitHubClient.SystemName)));
  }

  /// <summary>
  /// The TeamCityExecutor (REQ-014 AC2) and the one-time bundle links it hands out. In demo mode it
  /// always runs, against the fake TeamCity; otherwise when <c>Factory:Executors:TeamCity:Enabled</c>.
  /// </summary>
  public static IServiceCollection AddTeamCityExecutor(this IServiceCollection services, TeamCityExecutorOptions options)
  {
    if (!options.Enabled)
    {
      return services;
    }

    var url = new Uri(options.OrchestratorUrl, UriKind.Absolute);
    if (url.Scheme != Uri.UriSchemeHttps && !url.IsLoopback)
    {
      // The link is a bearer credential for the bundle: it must not travel in clear text.
      throw new InvalidOperationException($"Factory:Executors:TeamCity:OrchestratorUrl must be https:// (got {options.OrchestratorUrl})");
    }

    if (options.LinkLifetime < options.QueueAllowance)
    {
      throw new InvalidOperationException(
        $"Factory:Executors:TeamCity:LinkLifetime ({options.LinkLifetime}) must be at least QueueAllowance ({options.QueueAllowance}): a queued build downloads its bundle when it starts");
    }

    services.AddSingleton(options);
    services.AddSingleton(new GuardedSecret(options.CopilotTokenSecret));
    services.AddSingleton<IExecutor>(sp => new TeamCityExecutor(
      sp.GetRequiredService<OutboundWriter>(), sp.GetRequiredService<IBuildServer>(), sp.GetRequiredService<BundleLinks>(),
      sp.GetRequiredService<ISecretProvider>(), options, sp.GetRequiredService<TimeProvider>()));
    return services;
  }

  private static T Bind<T>(IConfiguration configuration, string section)
    where T : new() =>
    configuration.GetSection(section).Get<T>() ?? new T();
}

/// <summary>The configured store of the orchestrator's tokens (<c>Factory:Secrets</c>), before a mode wraps it.</summary>
public sealed record SecretStoreProvider(ISecretProvider Store);

/// <summary>Where the orchestrator keeps its source mirror: <c>&lt;DataDirectory&gt;/mirror</c> (REQ-021).</summary>
public sealed record SourceMirrorFolder(string Path);
