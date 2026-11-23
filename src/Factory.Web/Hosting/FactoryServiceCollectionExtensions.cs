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
using Factory.Executors.TeamCity;
using Factory.Executors.GitHub;
using Factory.Connectors.GitHub;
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
    // No board and no workflows unless a provider registers them (REQ-018); names for the audit.
    services.TryAddSingleton<ITicketBoard, NoBoard>();
    services.TryAddSingleton<IWorkflowService, NoWorkflows>();
    services.TryAddSingleton(new ProviderNames());
    services.AddSingleton<RefinementService>();
    var sourceRepository = Path.GetFullPath(options.SourceRepository, contentRoot);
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
    services.AddSingleton<HealthService>();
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
    services.AddSingleton<ITicketBoard>(_ => DemoData.CreateBoard());
    // The demo's GitHub Actions run the agent script's steps with a simulated runner (REQ-017 AC8).
    services.AddSingleton<IWorkflowService>(_ =>
    {
      var workflows = DemoData.CreateWorkflows();
      workflows.Runner = async (inputs, bundle, ct) =>
      {
        if (bundle is null)
        {
          return (false, new Dictionary<string, IReadOnlyDictionary<string, byte[]>>());
        }

        var (succeeded, files) = await DemoTeamCityAgent.RunBundleAsync(bundle, ct);
        // upload-artifact keeps a folder's content without the folder name.
        IReadOnlyDictionary<string, byte[]> artifact = files.ToDictionary(f => f.Key[Factory.Executors.TeamCity.AgentFiles.Folder.Length..], f => f.Value);
        return (succeeded, new Dictionary<string, IReadOnlyDictionary<string, byte[]>> { ["factory-out"] = artifact });
      };
      return workflows;
    });
    services.AddGitHubActionsExecutor(new GitHubActionsOptions { Enabled = true, PollInterval = TimeSpan.FromSeconds(2) });
    services.TryAddSingleton<IHunkReviewer, DemoHunkReviewer>();
    services.AddTeamCityExecutor(new TeamCityExecutorOptions { Enabled = true, PollInterval = TimeSpan.FromSeconds(2) });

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
    var providers = (configuration.GetSection(FactoryOptions.Section).Get<FactoryOptions>() ?? new FactoryOptions()).Providers;
    var teamCityExecutor = Bind<TeamCityExecutorOptions>(configuration, TeamCityExecutorOptions.Section);
    var actions = Bind<GitHubActionsOptions>(configuration, GitHubActionsOptions.Section);
    var usesGitHub = providers.Tickets == TicketProvider.GitHub || providers.Code == CodeProvider.GitHub || actions.Enabled;
    var teamCity = Bind<TeamCityOptions>(configuration, TeamCityOptions.Section);
    var usesTeamCity = teamCityExecutor.Enabled || !string.IsNullOrWhiteSpace(teamCity.BaseUrl);
    services.AddSingleton(new ProviderNames(
      providers.Tickets.ToString(), providers.Code.ToString(), "TeamCity", "GitHub Actions"));

    if (providers.Tickets == TicketProvider.Jira)
    {
      // Validated now, so a wrong or non-HTTPS URL stops the start instead of the first night run.
      var jira = Bind<JiraOptions>(configuration, JiraOptions.Section);
      var jiraUri = jira.BaseUri("Jira");
      services.AddSingleton(jira);
      services.AddHttpClient<JiraClient>(http => http.BaseAddress = jiraUri)
        .AddHttpMessageHandler(sp => new BearerTokenHandler(sp.GetRequiredService<ISecretProvider>(), jira.TokenSecret))
        .RedactLoggedHeaders(_ => true);
      services.AddTransient<IIssueTracker>(sp => sp.GetRequiredService<JiraClient>());
    }

    if (providers.Code == CodeProvider.Bitbucket)
    {
      var bitbucket = Bind<BitbucketOptions>(configuration, BitbucketOptions.Section);
      var bitbucketUri = bitbucket.BaseUri("Bitbucket");
      services.AddSingleton(bitbucket);
      services.AddSingleton<IGitPusher, GitCliPusher>();
      services.AddHttpClient<BitbucketClient>(http => http.BaseAddress = bitbucketUri)
        .AddHttpMessageHandler(sp => new BearerTokenHandler(sp.GetRequiredService<ISecretProvider>(), bitbucket.TokenSecret))
        .RedactLoggedHeaders(_ => true);
      services.AddTransient<ISourceControl>(sp => sp.GetRequiredService<BitbucketClient>());
    }

    if (usesGitHub)
    {
      services.AddGitHub(configuration, providers, actions);
    }

    if (usesTeamCity)
    {
      var teamCityUri = teamCity.BaseUri("TeamCity");
      services.AddSingleton(teamCity);
      services.AddHttpClient<TeamCityClient>(http => http.BaseAddress = teamCityUri)
        .AddHttpMessageHandler(sp => new BearerTokenHandler(sp.GetRequiredService<ISecretProvider>(), teamCity.TokenSecret))
        .RedactLoggedHeaders(_ => true);
      services.AddTransient<IBuildServer>(sp => sp.GetRequiredService<TeamCityClient>());
    }
    else
    {
      services.AddSingleton<IBuildServer, NoBuildServer>();
    }

    services.AddTeamCityExecutor(teamCityExecutor);
    return services;
  }

  /// <summary>
  /// GitHub (REQ-017): the issue tracker and the Projects board, the source control, and the Actions
  /// executor, each when its provider is selected. One HTTP client with the GitHub headers and the
  /// <c>github-token</c>; it does not follow redirects, so the token never goes to artifact storage.
  /// </summary>
  public static IServiceCollection AddGitHub(this IServiceCollection services, IConfiguration configuration, ProvidersOptions providers, GitHubActionsOptions actions)
  {
    var github = Bind<GitHubOptions>(configuration, GitHubOptions.Section);
    github.Validate();
    if (providers.Tickets == TicketProvider.GitHub && github.Project.Number <= 0)
    {
      throw new InvalidOperationException("Factory:GitHub:Project:Number is required when the tickets come from GitHub");
    }

    var api = github.BaseUri("GitHub");
    services.AddSingleton(github);
    services.AddTransient<GitHubHeadersHandler>();
    services.AddHttpClient(GitHubApi.ClientName, http => http.BaseAddress = api)
      .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false })
      .AddHttpMessageHandler<GitHubHeadersHandler>()
      .AddHttpMessageHandler(sp => new BearerTokenHandler(sp.GetRequiredService<ISecretProvider>(), github.TokenSecret))
      .RedactLoggedHeaders(_ => true);
    services.AddHttpClient(GitHubApi.StorageClientName);
    HttpClient Api(IServiceProvider sp) => sp.GetRequiredService<IHttpClientFactory>().CreateClient(GitHubApi.ClientName);

    if (providers.Tickets == TicketProvider.GitHub)
    {
      services.AddTransient<IIssueTracker>(sp => new GitHubIssueTracker(Api(sp), github));
      services.AddTransient<ITicketBoard>(sp => new GitHubProjectBoard(Api(sp), github));
    }

    if (providers.Code == CodeProvider.GitHub)
    {
      services.AddTransient<ISourceControl>(sp => new GitHubSourceControl(Api(sp), github, sp.GetRequiredService<ISecretProvider>()));
      // NightRunner, ReviewService and the health page find the repository through FactoryOptions.Repository.
      services.PostConfigure<FactoryOptions>(o => (o.CodeOwner, o.CodeName) = (github.Owner, github.Repository));
    }

    if (actions.Enabled)
    {
      services.AddTransient<IWorkflowService>(sp => new GitHubActionsClient(Api(sp), sp.GetRequiredService<IHttpClientFactory>().CreateClient(GitHubApi.StorageClientName), github, sp.GetRequiredService<ISecretProvider>()));
      services.AddGitHubActionsExecutor(actions);
    }

    return services;
  }

  /// <summary>The GitHub Actions executor; in demo mode against the in-memory workflows.</summary>
  public static IServiceCollection AddGitHubActionsExecutor(this IServiceCollection services, GitHubActionsOptions actions)
  {
    services.AddSingleton<IExecutor>(sp => new GitHubActionsExecutor(
      sp.GetRequiredService<OutboundWriter>(), sp.GetRequiredService<IWorkflowService>(), actions, sp.GetRequiredService<TimeProvider>()));
    return services;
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
    services.AddSingleton<IExecutor>(sp => new TeamCityExecutor(
      sp.GetRequiredService<OutboundWriter>(), sp.GetRequiredService<IBuildServer>(), sp.GetRequiredService<BundleLinks>(),
      sp.GetRequiredService<ISecretProvider>(), options, sp.GetRequiredService<TimeProvider>()));
    return services;
  }

  private static T Bind<T>(IConfiguration configuration, string section)
    where T : new() =>
    configuration.GetSection(section).Get<T>() ?? new T();
}
