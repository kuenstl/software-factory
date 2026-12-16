using Factory.Connectors.Fakes;
using Factory.Core;
using Factory.Core.Audit;
using Factory.Core.Bundles;
using Factory.Core.Configuration;
using Factory.Core.Evidence;
using Factory.Core.Execution;
using Factory.Core.Outbound;
using Factory.Core.Planning;
using Factory.Core.Ports;
using Factory.Core.Refinement;
using Factory.Core.Review;
using Factory.Core.Secrets;
using Factory.Executors.BuildAgent;
using Factory.Executors.Claude;
using Factory.Executors.Copilot;
using Factory.Executors.Fake;
using Factory.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace Factory.Web.Hosting;

/// <summary>
/// Plain dependency injection for the orchestrator. Read this file to see what runs; each part
/// lives in its own file (<c>FactoryServiceCollectionExtensions.*.cs</c>): the night, the agent
/// executors, and one per external system, so a feature touches only the files it concerns (ADR-0062).
/// </summary>
public static partial class FactoryServiceCollectionExtensions
{
  /// <summary>Options, persistence and the audit log: the same in every mode.</summary>
  public static IServiceCollection AddFactoryCore(this IServiceCollection services, IConfiguration configuration, string contentRoot)
  {
    RenamedSettings.Check(configuration);
    var options = configuration.GetSection(FactoryOptions.Section).Get<FactoryOptions>() ?? new FactoryOptions();
    services.Configure<FactoryOptions>(configuration.GetSection(FactoryOptions.Section));
    services.AddSingleton(TimeProvider.System);

    var dataDirectory = Path.GetFullPath(options.DataDirectory, contentRoot);
    CreateDataDirectory(dataDirectory);
    var workDirectory = WorkDirectory(dataDirectory, options.Mode);
    Directory.CreateDirectory(workDirectory);
    // Real mode never opens a database the demo wrote before ADR-0064 (REQ-001 AC8, ADR-0072).
    services.AddSingleton(new LegacyDemoMove(options.Mode == FactoryMode.Demo ? null : LegacyDemoDatabase.MoveAside(dataDirectory)));
    AddPersistence(services, configuration, options, dataDirectory, workDirectory);

    // Factory configuration and context bundles (REQ-010, REQ-011).
    services.AddSingleton<IConfigVersionSource, GitConfigVersionSource>();
    services.AddSingleton<FactoryConfigLoader>();
    services.AddSingleton<FactoryConfigSource>();
    services.AddSingleton<AttentionSource>();
    AddHealth(services);
    services.AddSingleton<OutboundWriter>();
    services.AddSingleton<WorkflowTransitions>();
    // No outbound write may carry one of the factory's own tokens (ADR-0018); each mode adds the names it uses.
    services.AddSingleton<SecretLeakCheck>();
    services.AddSingleton<RefinementService>();
    // The checks against today's code in progress, and the factory starting them on its own (REQ-002 AC35, ADR-mj3n).
    services.AddSingleton<ScenarioCheckRuns>();
    services.AddSingleton<AutomaticScenarioChecks>();
    services.AddHostedService(sp => sp.GetRequiredService<AutomaticScenarioChecks>());
    services.AddSingleton<PlanWritings>();
    services.AddSingleton<RunProgress>();
    services.AddSingleton<RunWaits>(); // REQ-bzw6
    services.AddSingleton<AgentActivities>();
    // The mirror is always <DataDirectory>/mirror (REQ-021). Demo mode fills it from
    // SourceRepository; otherwise it is fetched from Bitbucket or GitHub and the agents read it.
    var mirrorFolder = new SourceMirrorFolder(Path.Combine(dataDirectory, "mirror"));
    services.AddSingleton(mirrorFolder);
    var sourceRepository = options.Mode == FactoryMode.Demo ? Path.GetFullPath(options.SourceRepository, contentRoot) : mirrorFolder.Path;
    // A person's absolute path inside the repository becomes a repository path, as the agent's does (REQ-034 AC4.2).
    services.AddSingleton(sp => ActivatorUtilities.CreateInstance<PlanningService>(sp, sourceRepository));
    services.AddSingleton(new BundleStore(Path.Combine(workDirectory, "bundles")));
    services.AddSingleton<BundleLinks>();
    // Beside the bundles, so demo mode never shows a real run's trajectory (REQ-006, ADR-0064).
    services.AddSingleton(new TrajectoryStore(Path.Combine(workDirectory, "trajectories")));
    // A sealed record of each run when it ends, beside its context bundle (REQ-j3p3, ADR-gs3c).
    services.AddSingleton(new EvidenceStore(Path.Combine(workDirectory, "evidence")));
    services.AddSingleton<EvidenceWriter>();

    AddNight(services, sourceRepository, mirrorFolder);
    AddAgentExecutors(services, configuration, sourceRepository);
    return services;
  }

  /// <summary>
  /// Where the mode keeps its database and its context bundles (REQ-001 AC7, ADR-0064): demo mode in
  /// <c>&lt;DataDirectory&gt;/demo</c>, so real mode never shows the demo's tickets, runs or audit entries;
  /// real mode in the data folder itself, where it always was. Tokens, settings and the mirror stay shared.
  /// </summary>
  public static string WorkDirectory(string dataDirectory, FactoryMode mode) =>
    mode == FactoryMode.Demo ? Path.Combine(dataDirectory, "demo") : dataDirectory;

  private static void AddPersistence(IServiceCollection services, IConfiguration configuration, FactoryOptions options, string dataDirectory, string workDirectory)
  {
    var database = Path.Combine(workDirectory, "factory.db");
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
    // The tracker's page of an issue (REQ-002 AC28); Jira and GitHub Issues replace it, demo mode has none.
    services.TryAddSingleton(IssueLinks.None);
    services.AddSingleton<TicketSyncLoop>();
    services.AddHostedService(sp => sp.GetRequiredService<TicketSyncLoop>());
  }

  /// <summary>
  /// Demo mode (REQ-001): every external system is an in-memory fake; the executors are the
  /// <see cref="FakeExecutor"/> and the BuildAgentExecutor against the fake TeamCity.
  /// </summary>
  public static IServiceCollection AddFactoryDemo(this IServiceCollection services)
  {
    // Demo mode always uses its own systems, project and repository: real mode's settings stay shared
    // (REQ-001 AC7), and a sync of real mode's project would remove the demo's tickets (REQ-001 AC2).
    services.PostConfigure<FactoryOptions>(UseTheDemosSystems);
    services.AddSingleton<IIssueTracker>(sp => DemoData.CreateJira(sp.GetRequiredService<TimeProvider>()));
    // GitHub issues as refinement context (REQ-037).
    services.AddSingleton<IGitHubIssues>(DemoData.CreateGitHubIssues());
    // A review fix adds a commit to a pull request's branch: the demo source mirror combines the branch's commits (ADR-wkm7).
    services.AddSingleton<ISourceControl>(sp => DemoData.CreateBitbucket(
      sp.GetRequiredService<TimeProvider>(),
      sp.GetService<ISourceMirror>() is DemoSourceMirror mirror ? mirror.CombineAsync : null));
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
    // Paced in the demo, so a run's page shows its progress (REQ-006 AC11).
    services.AddSingleton<IExecutor>(sp => new FakeExecutor(sp.GetRequiredService<IOptions<FactoryOptions>>().Value.DemoRunStepDelay, sp.GetRequiredService<TimeProvider>()));
    services.TryAddSingleton<IRefinementAgent, DemoRefinementAgent>();
    services.TryAddSingleton<IStepWriter, DemoStepWriter>();
    services.TryAddSingleton<IPlanningAgent, DemoPlanningAgent>();
    services.TryAddSingleton<IHunkReviewer, DemoHunkReviewer>();
    services.AddSingleton<ISecretProvider>(sp => new DemoSecretProvider(sp.GetRequiredService<SecretStoreProvider>().Store));
    services.AddBuildAgentExecutor(new BuildAgentExecutorOptions { Enabled = true, PollInterval = TimeSpan.FromSeconds(2) });
    AddDemoConnectionChecks(services);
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
    AddAgentConnectionChecks(services, Bind<CopilotSdkOptions>(configuration, CopilotSdkOptions.Section), Bind<ClaudeOptions>(configuration, ClaudeOptions.Section));
    return services;
  }

  /// <summary>The demo's tracker, project and repository, whatever real mode's settings name (REQ-001 AC2).</summary>
  internal static void UseTheDemosSystems(FactoryOptions options)
  {
    options.IssueTracker = IssueTrackerSystem.Jira;
    options.JiraProjectKey = DemoData.ProjectKey;
    options.IssueRepository = new RepositoryOptions { Owner = "", Name = "" };
    options.SourceControl = SourceControlSystem.Bitbucket;
    options.BuildServer = BuildServerSystem.TeamCity;
    options.Repository = new RepositoryOptions { Owner = DemoData.Repository.ProjectKey, Name = DemoData.Repository.Slug };
  }

  /// <summary>
  /// Bundles, workspaces and the database hold ticket text and source: on Linux and macOS only the factory's account
  /// opens the data directory (mode 0700, QUAL-010). A directory that exists and belongs to another account (a mounted
  /// volume) cannot be narrowed by the factory and is used as it is; whoever provides it decides who opens it.
  /// </summary>
  internal static void CreateDataDirectory(string path)
  {
    if (OperatingSystem.IsWindows())
    {
      Directory.CreateDirectory(path);
      return;
    }

    const UnixFileMode OwnerOnly = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
    Directory.CreateDirectory(path, OwnerOnly);
    try
    {
      File.SetUnixFileMode(path, OwnerOnly);
    }
    catch (Exception e) when (e is UnauthorizedAccessException or IOException)
    {
      // Not the factory's directory to change.
    }
  }

  /// <summary>The <c>Host</c> names laptop hosting answers unless <c>AllowedHosts</c> names others.</summary>
  public static readonly string[] LaptopHosts = [.. Desktop.DesktopHosting.AllowedHosts, "[::1]"];

  /// <summary>
  /// Laptop hosting in demo mode (REQ-001 AC3): every request from this machine is signed in as the
  /// fixed dev user. Desktop hosting signs in with its token instead (<c>DesktopHosting</c>).
  /// It answers only the <c>Host</c> names <c>localhost</c>, <c>127.0.0.1</c> and <c>[::1]</c>: a page of another
  /// site whose name was rebound to this machine would otherwise be signed in too. A setup that reaches the demo
  /// under another name (a forwarded port, a tunnel) names it in ASP.NET Core's <c>AllowedHosts</c> setting.
  /// </summary>
  /// <param name="configuration">Read for <c>AllowedHosts</c>; <c>*</c>, the shipped value, and nothing mean the loopback names.</param>
  public static IServiceCollection AddDemoSignIn(this IServiceCollection services, IConfiguration? configuration = null)
  {
    var named = (configuration?["AllowedHosts"] ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    services.Configure<Microsoft.AspNetCore.HostFiltering.HostFilteringOptions>(o =>
    {
      o.AllowedHosts = named.Length == 0 || named.Contains("*") ? LaptopHosts : named;
      o.AllowEmptyHosts = false;
    });
    services.AddAuthentication(DemoAuthenticationHandler.SchemeName)
      .AddScheme<Microsoft.AspNetCore.Authentication.AuthenticationSchemeOptions, DemoAuthenticationHandler>(DemoAuthenticationHandler.SchemeName, null);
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
