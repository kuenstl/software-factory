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
using Factory.Core.Planning;
using Factory.Core.Ports;
using Factory.Core.Refinement;
using Factory.Core.Review;
using Factory.Core.Secrets;
using Factory.Core.Verification;
using Factory.Executors.BuildAgent;
using Factory.Executors.Claude;
using Factory.Executors.Copilot;
using Factory.Executors.Fake;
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
    RenamedSettings.Check(configuration);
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
      ? ProtectedSecretStore.Open(dataDirectory, Server.ServerOptions.KeyProtectionDescriptorOf(configuration))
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
    services.AddSingleton<PlanningService>();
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
    services.AddSingleton<PlanApprovalService>();
    services.AddSingleton<NightRunner>();
    services.AddHostedService<NightScheduler>();
    services.AddSingleton<IVerifier>(_ => new GitVerifier(
      new StepBindingScenarioRunner(DemoThermostatBindings.Create(), TimeSpan.FromMinutes(5)), new NoMutationTesting(), TimeSpan.FromMinutes(10)));
    // The draft's check against today's code runs the same scenarios without a patch (REQ-002 AC22, ADR-0050).
    services.AddSingleton<IScenarioBaseline>(_ => new GitScenarioBaseline(new StepBindingScenarioRunner(DemoThermostatBindings.Create(), TimeSpan.FromMinutes(5))));
    // The risk-based review (REQ-007): the Copilot reviewer when enabled, else the demo reviewer.
    services.AddSingleton<ReviewService>();
    services.AddSingleton<IPatchedFiles, GitPatchedFiles>();
    services.TryAddSingleton<ISourceMirror>(new DemoSourceMirror(sourceRepository, mirrorFolder.Path));

    // The agent executors on this machine (REQ-014): Copilot SDK ("copilot-sdk") and Claude
    // ("claude", ADR-0039), in any mode, each when configured; a run names the one it uses.
    // They get the secret provider only for their own credential (the Copilot token, the
    // Anthropic API key); they never see Jira, Bitbucket or TeamCity tokens (QUAL-001).
    var copilot = configuration.GetSection(CopilotSdkOptions.Section).Get<CopilotSdkOptions>() ?? new CopilotSdkOptions();
    var claude = configuration.GetSection(ClaudeOptions.Section).Get<ClaudeOptions>() ?? new ClaudeOptions();
    if (copilot.Enabled)
    {
      services.AddSingleton(new GuardedSecret(copilot.TokenSecret));
      services.AddSingleton(copilot);
      services.AddSingleton<CopilotSdkRuntime>();
      services.AddSingleton<IExecutor>(sp => new CopilotSdkExecutor(sp.GetRequiredService<CopilotSdkRuntime>(), copilot, sp.GetRequiredService<TimeProvider>()));
    }

    if (claude.Enabled)
    {
      if (claude.Effort is { } effort)
      {
        ClaudeRuntime.EffortOf(effort); // a misspelt effort stops the start, not the first run
      }

      services.AddSingleton(new GuardedSecret(claude.ApiKeySecret));
      services.AddSingleton(claude);
      services.AddSingleton<ClaudeRuntime>();
      services.AddSingleton<IExecutor>(sp => new CopilotSdkExecutor(sp.GetRequiredService<ClaudeRuntime>(), claude, sp.GetRequiredService<TimeProvider>(), ClaudeRuntime.ExecutorName));
    }

    // The refinement chat, the planning agent (REQ-034) and the review use one agent: Copilot when it is enabled, else Claude.
    if (copilot.Enabled || claude.Enabled)
    {
      AgentOptions chat = copilot.Enabled ? copilot : claude;
      IAgentRuntime Runtime(IServiceProvider sp) => copilot.Enabled ? sp.GetRequiredService<CopilotSdkRuntime>() : sp.GetRequiredService<ClaudeRuntime>();
      services.AddSingleton<IRefinementAgent>(sp => new CopilotRefinementAgent(Runtime(sp), chat, sourceRepository));
      services.AddSingleton<IPlanningAgent>(sp => new CopilotPlanningAgent(Runtime(sp), chat, sourceRepository));
      services.AddSingleton<IHunkReviewer>(sp => new CopilotHunkReviewer(Runtime(sp), chat, sourceRepository));
    }

    return services;
  }

  /// <summary>
  /// Demo mode (REQ-001): every external system is an in-memory fake; the executors are the
  /// <see cref="FakeExecutor"/> and the BuildAgentExecutor against the fake TeamCity.
  /// </summary>
  public static IServiceCollection AddFactoryDemo(this IServiceCollection services, IConfiguration configuration)
  {
    // The tickets: the demo Jira project ACME, or the demo repository's GitHub issues (REQ-039).
    var issueTracker = Bind<FactoryOptions>(configuration, FactoryOptions.Section).IssueTracker;
    if (issueTracker == IssueTrackerSystem.GitHub)
    {
      services.AddSingleton(new IssueProject(IssueTrackerSystem.GitHub, DemoData.GitHubIssuePrefix));
      services.AddSingleton<IIssueTracker>(sp => DemoData.CreateGitHubIssueTracker(sp.GetRequiredService<TimeProvider>()));
    }
    else
    {
      services.AddSingleton(sp => new IssueProject(IssueTrackerSystem.Jira, sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<FactoryOptions>>().Value.JiraProjectKey));
      services.AddSingleton<IIssueTracker>(sp => DemoData.CreateJira(sp.GetRequiredService<TimeProvider>()));
    }

    // GitHub issues as refinement context (REQ-037).
    services.AddSingleton<IGitHubIssues>(DemoData.CreateGitHubIssues());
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
    services.TryAddSingleton<IPlanningAgent, DemoPlanningAgent>();
    services.TryAddSingleton<IHunkReviewer, DemoHunkReviewer>();
    services.AddSingleton<ISecretProvider>(sp => new DemoSecretProvider(sp.GetRequiredService<SecretStoreProvider>().Store));
    services.AddBuildAgentExecutor(new BuildAgentExecutorOptions { Enabled = true, PollInterval = TimeSpan.FromSeconds(2) });
    return services;
  }

  /// <summary>
  /// Real mode (REQ-031, ADR-0033): the real Jira client, the configured source control and build
  /// server clients and the source mirror (<see cref="AddFactoryConnectors"/>, REQ-032, REQ-033), tokens straight from the
  /// protected store, and the Copilot or Claude agent registered by <see cref="AddFactoryCore"/>. No fake,
  /// canned agent or demo sign-in. A setup <see cref="RealMode"/> refuses stops the start.
  /// </summary>
  public static IServiceCollection AddFactoryProduction(this IServiceCollection services, IConfiguration configuration)
  {
    RealMode.EnsureCanStart(
      Bind<FactoryOptions>(configuration, FactoryOptions.Section),
      Bind<CopilotSdkOptions>(configuration, CopilotSdkOptions.Section),
      Bind<ClaudeOptions>(configuration, ClaudeOptions.Section),
      Bind<BuildAgentExecutorOptions>(configuration, BuildAgentExecutorOptions.Section));
    services.AddSingleton<ISecretProvider>(sp => sp.GetRequiredService<SecretStoreProvider>().Store);
    services.AddFactoryConnectors(configuration);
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
  /// The issue tracker that <c>Factory:IssueTracker</c> names (Jira DC from <c>Factory:Jira</c>, REQ-015, or the
  /// repository's GitHub issues, REQ-039), the source control client that <c>Factory:SourceControl</c> names
  /// (Bitbucket DC from <c>Factory:Bitbucket</c>, or GitHub from <c>Factory:GitHub</c>, REQ-032) and the
  /// build server that <c>Factory:BuildServer</c> names (TeamCity from <c>Factory:TeamCity</c>, or GitHub
  /// Actions from <c>Factory:GitHub</c>, REQ-033). Only the named systems are bound and validated. Tokens
  /// come from the registered <see cref="ISecretProvider"/> through <see cref="BearerTokenHandler"/>;
  /// base URLs must be HTTPS.
  /// </summary>
  public static IServiceCollection AddFactoryConnectors(this IServiceCollection services, IConfiguration configuration)
  {
    var factory = Bind<FactoryOptions>(configuration, FactoryOptions.Section);
    var repo = new RepositoryRef(factory.Repository.Owner, factory.Repository.Name);
    var usesGitHub = factory.SourceControl == SourceControlSystem.GitHub || factory.BuildServer == BuildServerSystem.GitHubActions
      || factory.IssueTracker == IssueTrackerSystem.GitHub;
    var github = Bind<GitHubOptions>(configuration, GitHubOptions.Section);
    if (usesGitHub)
    {
      var githubUri = github.BaseUri("GitHub");
      github.GitUri();
      services.AddSingleton(github);
      services.AddSingleton(new GuardedSecret(github.TokenSecret));
      services.AddHttpClient(GitHubHttpClient, http => http.BaseAddress = githubUri)
        .AddHttpMessageHandler(sp => new BearerTokenHandler(sp.GetRequiredService<ISecretProvider>(), github.TokenSecret))
        .RedactLoggedHeaders(_ => true);
      // GitHub issues as refinement context (REQ-037), with the same token.
      services.AddTransient<IGitHubIssues>(sp => new GitHubIssuesClient(GitHubHttp(sp), github));
      if (github.TokenSource == GitHubTokenSource.GhCli)
      {
        // The token from the GitHub CLI's sign-in, else the stored one (REQ-039 AC8, ADR-0053).
        DecorateSecretProvider(services, (sp, inner) => new GhCliSecretProvider(inner, github, sp.GetService<TimeProvider>() ?? TimeProvider.System));
      }
    }

    if (factory.IssueTracker == IssueTrackerSystem.GitHub)
    {
      // The repository's issues are the tickets (REQ-039); no Jira settings are needed.
      var prefix = GitHubIssueKeys.Prefix(github, repo.Slug);
      services.AddSingleton(new IssueProject(IssueTrackerSystem.GitHub, prefix));
      services.AddTransient<IIssueTracker>(sp => new GitHubIssueTracker(GitHubHttp(sp), github, repo));
    }
    else
    {
      AddJira(services, Bind<JiraOptions>(configuration, JiraOptions.Section), factory.JiraProjectKey);
    }

    if (factory.SourceControl == SourceControlSystem.GitHub)
    {
      AddGitHub(services, github, repo);
    }
    else
    {
      AddBitbucket(services, Bind<BitbucketOptions>(configuration, BitbucketOptions.Section), repo);
    }

    var executor = Bind<BuildAgentExecutorOptions>(configuration, BuildAgentExecutorOptions.Section);
    if (factory.BuildServer == BuildServerSystem.GitHubActions)
    {
      services.AddTransient<IBuildServer>(sp => new GitHubActionsClient(GitHubHttp(sp), github, repo));
      // Dispatch inputs are not secret: the workflow reads the Copilot token from a repository secret.
      executor.SendCopilotToken = false;
      if (executor.BuildTypeId == new BuildAgentExecutorOptions().BuildTypeId)
      {
        executor.BuildTypeId = GitHubActionsWorkflow;
      }
    }
    else
    {
      AddTeamCity(services, Bind<TeamCityOptions>(configuration, TeamCityOptions.Section));
    }

    services.AddBuildAgentExecutor(executor);
    return services;
  }

  /// <summary>The workflow file the build-agent executor dispatches by default (github-actions/factory-ai-run.yml).</summary>
  public const string GitHubActionsWorkflow = "factory-ai-run.yml";

  private const string GitHubHttpClient = "github";

  private static HttpClient GitHubHttp(IServiceProvider sp) => sp.GetRequiredService<IHttpClientFactory>().CreateClient(GitHubHttpClient);

  private static void AddJira(IServiceCollection services, JiraOptions jira, string projectKey)
  {
    // Validated now, so a wrong or non-HTTPS URL stops the start instead of the first night run.
    var jiraUri = jira.BaseUri("Jira");
    services.AddSingleton(jira);
    services.AddSingleton(new GuardedSecret(jira.TokenSecret));
    services.AddSingleton(new IssueProject(IssueTrackerSystem.Jira, projectKey));
    services.AddHttpClient<JiraClient>(http => http.BaseAddress = jiraUri)
      .AddHttpMessageHandler(sp => new BearerTokenHandler(sp.GetRequiredService<ISecretProvider>(), jira.TokenSecret))
      .RedactLoggedHeaders(_ => true);
    services.AddTransient<IIssueTracker>(sp => sp.GetRequiredService<JiraClient>());
  }

  /// <summary>Wraps the registered <see cref="ISecretProvider"/> (the last registration wins) in <paramref name="wrap"/>.</summary>
  private static void DecorateSecretProvider(IServiceCollection services, Func<IServiceProvider, ISecretProvider, ISecretProvider> wrap)
  {
    var registered = services.LastOrDefault(d => d.ServiceType == typeof(ISecretProvider));
    if (registered is null)
    {
      return;
    }

    ISecretProvider Inner(IServiceProvider sp) =>
      registered.ImplementationInstance as ISecretProvider
      ?? (registered.ImplementationFactory is { } factory ? (ISecretProvider)factory(sp) : (ISecretProvider)ActivatorUtilities.CreateInstance(sp, registered.ImplementationType!));
    services.Replace(ServiceDescriptor.Singleton(sp => wrap(sp, Inner(sp))));
  }

  private static void AddTeamCity(IServiceCollection services, TeamCityOptions teamCity)
  {
    var baseUri = teamCity.BaseUri("TeamCity");
    services.AddSingleton(teamCity);
    services.AddSingleton(new GuardedSecret(teamCity.TokenSecret));
    services.AddHttpClient<TeamCityClient>(http => http.BaseAddress = baseUri)
      .AddHttpMessageHandler(sp => new BearerTokenHandler(sp.GetRequiredService<ISecretProvider>(), teamCity.TokenSecret))
      .RedactLoggedHeaders(_ => true);
    services.AddTransient<IBuildServer>(sp => sp.GetRequiredService<TeamCityClient>());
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
    github.GitUri();
    services.AddSingleton<IGitPusher>(new GitCliPusher(github));
    services.AddTransient(sp => new GitHubClient(GitHubHttp(sp), github, sp.GetRequiredService<IGitPusher>(), sp.GetRequiredService<ISecretProvider>()));
    services.AddTransient<ISourceControl>(sp => sp.GetRequiredService<GitHubClient>());
    services.Replace(ServiceDescriptor.Singleton<ISourceMirror>(sp => new GitSourceMirror(
      sp.GetRequiredService<GitHubClient>().CloneUrl(repo), sp.GetRequiredService<SourceMirrorFolder>().Path,
      sp.GetRequiredService<ISecretProvider>(), github, GitHubClient.SystemName)));
  }

  /// <summary>
  /// The BuildAgentExecutor (REQ-014 AC2) and the one-time bundle links it hands out. In demo mode it
  /// always runs, against the fake TeamCity; otherwise when <c>Factory:Executors:BuildAgent:Enabled</c>.
  /// </summary>
  public static IServiceCollection AddBuildAgentExecutor(this IServiceCollection services, BuildAgentExecutorOptions options)
  {
    if (!options.Enabled)
    {
      return services;
    }

    var url = new Uri(options.OrchestratorUrl, UriKind.Absolute);
    if (url.Scheme != Uri.UriSchemeHttps && !url.IsLoopback)
    {
      // The link is a bearer credential for the bundle: it must not travel in clear text.
      throw new InvalidOperationException($"Factory:Executors:BuildAgent:OrchestratorUrl must be https:// (got {options.OrchestratorUrl})");
    }

    if (options.LinkLifetime < options.QueueAllowance)
    {
      throw new InvalidOperationException(
        $"Factory:Executors:BuildAgent:LinkLifetime ({options.LinkLifetime}) must be at least QueueAllowance ({options.QueueAllowance}): a queued build downloads its bundle when it starts");
    }

    services.AddSingleton(options);
    services.AddSingleton(new GuardedSecret(options.CopilotTokenSecret));
    services.AddSingleton<IExecutor>(sp => new BuildAgentExecutor(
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
