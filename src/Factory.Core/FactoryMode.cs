namespace Factory.Core;

/// <summary>How the orchestrator is wired (REQ-001).</summary>
public enum FactoryMode
{
  /// <summary>All external systems are in-memory fakes, the executor is the FakeExecutor, a fixed dev user is signed in.</summary>
  Demo,

  /// <summary>
  /// Real Jira, Bitbucket and TeamCity and the Copilot agent (REQ-031, ADR-0033). Needs a hosting
  /// that signs people in and the protected secret store.
  /// </summary>
  Production,
}

/// <summary>How the backend is reached (ADR-0020, ADR-0021, ADR-0030); orthogonal to <see cref="FactoryMode"/>.</summary>
public enum FactoryHosting
{
  /// <summary><c>dotnet run</c> on the configured URL; demo mode signs in every request from this machine.</summary>
  Laptop,

  /// <summary>
  /// The desktop app's backend (REQ-017): loopback on a free port, a token per start, a loopback
  /// <c>Host</c> header, one backend per user.
  /// </summary>
  Desktop,

  /// <summary>A Windows Service on a team server: HTTPS only, Windows authentication, one AD group (REQ-018, ADR-0037).</summary>
  Server,
}

/// <summary>Where the orchestrator's tokens come from (QUAL-005).</summary>
public enum SecretStore
{
  /// <summary><c>FACTORY_SECRET_&lt;NAME&gt;</c> environment variables: development only.</summary>
  Environment,

  /// <summary>Files under <c>&lt;DataDirectory&gt;/secrets</c>, encrypted with ASP.NET Core Data Protection; on Windows its keys with DPAPI for the user (ADR-0030).</summary>
  Protected,
}

/// <summary>The <c>Factory</c> section of the configuration.</summary>
public class FactoryOptions
{
  public const string Section = "Factory";

  public FactoryMode Mode { get; set; } = FactoryMode.Demo;

  /// <summary>How the backend is reached (ADR-0030).</summary>
  public FactoryHosting Hosting { get; set; } = FactoryHosting.Laptop;

  /// <summary>Where the orchestrator's tokens come from (QUAL-005, ADR-0030).</summary>
  public SecretStore Secrets { get; set; } = SecretStore.Environment;

  /// <summary>
  /// Desktop hosting only: the folder of <c>backend.json</c> and the lock file (REQ-017 AC4, AC8).
  /// Empty means <c>%LOCALAPPDATA%\SoftwareFactory</c> on Windows, <c>$XDG_STATE_HOME/software-factory</c>
  /// (or <c>~/.local/state/software-factory</c>) on Linux and the application support folder on macOS.
  /// </summary>
  public string StateDirectory { get; set; } = "";

  /// <summary>Folder for the database, bundles, workspaces and trajectories.</summary>
  public string DataDirectory { get; set; } = "App_Data";

  /// <summary>
  /// The team's <c>factory/</c> folder (REQ-010), relative to the content root
  /// or absolute. The default finds this repository's folder from <c>src/Factory.Web</c>.
  /// </summary>
  public string ConfigDirectory { get; set; } = "../../factory";

  /// <summary>
  /// Demo mode only: the folder the demo source mirror is copied from (ADR-0010). The default is the
  /// demo repository. Outside demo mode the mirror is fetched from Bitbucket into
  /// <c>&lt;DataDirectory&gt;/mirror</c> and this setting is not used (REQ-021).
  /// </summary>
  public string SourceRepository { get; set; } = "../../samples/demo-repo";

  /// <summary>The branch runs start from and pull requests target.</summary>
  public string BaseBranch { get; set; } = "main";

  /// <summary>
  /// How long the ticket sync at start may take before the backend listens anyway (REQ-031 AC5):
  /// a Jira that does not answer must not keep the app from opening.
  /// </summary>
  public TimeSpan StartupSyncTimeout { get; set; } = TimeSpan.FromSeconds(10);

  /// <summary>How long one connectivity check of the health page may take before it counts as failed (REQ-008 AC1).</summary>
  public TimeSpan ConnectionCheckTimeout { get; set; } = TimeSpan.FromSeconds(10);

  /// <summary>
  /// How often the tickets are synced again while the backend runs (REQ-031 AC7, ADR-0079), so an
  /// issue created in the tracker shows up without a restart. Zero turns it off; tests sync by hand.
  /// </summary>
  public TimeSpan TicketSyncInterval { get; set; } = TimeSpan.FromMinutes(1);

  /// <summary>
  /// Demo mode only: how long the FakeExecutor waits between the lines of its canned trajectory, so a
  /// demo run's page shows its progress (REQ-006 AC11). Zero answers at once; tests and the e2e run set it.
  /// </summary>
  public TimeSpan DemoRunStepDelay { get; set; } = TimeSpan.FromSeconds(1);

  /// <summary>Whether the night scheduler ticks on its own (REQ-004). Tests turn it off and tick by hand.</summary>
  public bool SchedulerEnabled { get; set; } = true;

  /// <summary>
  /// Where the tickets come from (REQ-039): <see cref="IssueTrackerSystem.Jira"/> (default, <c>Factory:Jira</c>,
  /// project <see cref="JiraProjectKey"/>) or <see cref="IssueTrackerSystem.GitHubIssues"/> (<c>Factory:GitHub</c>,
  /// repository <see cref="IssueRepository"/>). Demo mode always uses the in-memory fake.
  /// </summary>
  public IssueTrackerSystem IssueTracker { get; set; } = IssueTrackerSystem.Jira;

  /// <summary>The Jira project whose tickets the factory works on.</summary>
  public string JiraProjectKey { get; set; } = "ACME";

  /// <summary>
  /// GitHub Issues only: the repository whose issues are the tickets (<c>Factory:IssueRepository</c>,
  /// REQ-039). Empty owner and name mean <see cref="Repository"/>, the repository the agents change.
  /// </summary>
  public RepositoryOptions IssueRepository { get; set; } = new() { Owner = "", Name = "" };

  /// <summary>
  /// The tracker's project as the <c>IIssueTracker</c> calls take it: the Jira project key, or
  /// <c>owner/name</c> of the GitHub repository whose issues are the tickets.
  /// </summary>
  public string TrackerProject => IssueTracker == IssueTrackerSystem.GitHubIssues ? IssueRepositoryOrDefault.ToString() : JiraProjectKey;

  /// <summary><see cref="IssueRepository"/>, or <see cref="Repository"/> when it names none.</summary>
  public RepositoryOptions IssueRepositoryOrDefault =>
    string.IsNullOrWhiteSpace(IssueRepository.Owner) || string.IsNullOrWhiteSpace(IssueRepository.Name) ? Repository : IssueRepository;

  /// <summary>
  /// Where the repository the agents change is hosted (REQ-032): <see cref="SourceControlSystem.Bitbucket"/>
  /// (default, <c>Factory:Bitbucket</c>) or <see cref="SourceControlSystem.GitHub"/> (<c>Factory:GitHub</c>).
  /// Demo mode always uses the in-memory fake.
  /// </summary>
  public SourceControlSystem SourceControl { get; set; } = SourceControlSystem.Bitbucket;

  /// <summary>The repository the agents change (<c>Factory:Repository</c>).</summary>
  public RepositoryOptions Repository { get; set; } = new();

  /// <summary>How that repository's hidden scenarios run (<c>Factory:Scenarios</c>, REQ-013 AC5, ADR-0085).</summary>
  public ScenarioOptions Scenarios { get; set; } = new();

  /// <summary>Mutation testing on this machine (REQ-bgg8, ADR-9x4h).</summary>
  public MutationOptions Mutation { get; set; } = new();

  /// <summary>How long the files of ended runs are kept (REQ-h8t7).</summary>
  public RetentionOptions Retention { get; set; } = new();

  /// <summary>
  /// What runs the AI builds of the build-agent executor (REQ-033): <see cref="BuildServerSystem.TeamCity"/>
  /// (default, <c>Factory:TeamCity</c>) or <see cref="BuildServerSystem.GitHubActions"/> (<c>Factory:GitHub</c>).
  /// Demo mode always uses the in-memory fake.
  /// </summary>
  public BuildServerSystem BuildServer { get; set; } = BuildServerSystem.TeamCity;

  /// <summary>
  /// The built web UI (REQ-020), served at the root: the output of <c>npm run build</c> in
  /// <c>ui/</c>. Relative to the content root or absolute.
  /// </summary>
  public string UiDirectory { get; set; } = "wwwroot/ui";

  /// <summary>The user name signed in in demo mode.</summary>
  public string DemoUser { get; set; } = "demo.developer";
}

/// <summary>The systems the tickets can come from (<c>Factory:IssueTracker</c>, REQ-039).</summary>
public enum IssueTrackerSystem
{
  /// <summary>Jira Data Center (REQ-015).</summary>
  Jira,

  /// <summary>The issues of a repository on github.com or GitHub Enterprise Server.</summary>
  GitHubIssues,
}

/// <summary>The systems that can host the repository the agents change (<c>Factory:SourceControl</c>, REQ-032).</summary>
public enum SourceControlSystem
{
  /// <summary>Bitbucket Data Center (REQ-015).</summary>
  Bitbucket,

  /// <summary>github.com or GitHub Enterprise Server.</summary>
  GitHub,
}

/// <summary>The systems that can run the build-agent executor's AI builds (<c>Factory:BuildServer</c>, REQ-033).</summary>
public enum BuildServerSystem
{
  /// <summary>TeamCity (REQ-014 AC2).</summary>
  TeamCity,

  /// <summary>GitHub Actions on github.com or GitHub Enterprise Server.</summary>
  GitHubActions,
}

/// <summary>The <c>Factory:Repository</c> section: the repository the agents change (REQ-032).</summary>
public sealed class RepositoryOptions
{
  /// <summary>The Bitbucket project key, or the GitHub user or organisation.</summary>
  public string Owner { get; set; } = "ACME";

  /// <summary>The Bitbucket repository slug, or the GitHub repository name.</summary>
  public string Name { get; set; } = "thermostat";

  public override string ToString() => $"{Owner}/{Name}";
}

/// <summary>What runs the hidden scenarios (<c>Factory:Scenarios:Runner</c>, ADR-0085).</summary>
public enum ScenarioRunnerKind
{
  /// <summary>The repository's own Reqnroll step definitions, as they are on the base commit.</summary>
  Reqnroll,

  /// <summary>The demo step bindings compiled into the factory (ADR-0013); to be removed.</summary>
  StepBindings,
}

/// <summary>The <c>Factory:Scenarios</c> section: where the repository keeps its Reqnroll step definitions (ADR-0085).</summary>
public sealed class ScenarioOptions
{
  public ScenarioRunnerKind Runner { get; set; } = ScenarioRunnerKind.Reqnroll;

  /// <summary>Repository-relative folder of the test project that references <c>Reqnroll.xUnit</c>.</summary>
  public string Project { get; set; } = "tests/Acme.Thermostat.Tests";

  /// <summary>Repository-relative folder of its step definitions; verification uses them as the base commit has them.</summary>
  public string Steps { get; set; } = "tests/Acme.Thermostat.Tests/Steps";

  /// <summary>
  /// Repository-relative folder of the factory's own Reqnroll project, used while <see cref="Project"/> does not
  /// reference Reqnroll: generated by the factory, or added by an earlier factory pull request (REQ-qj87 AC2, ADR-phw6).
  /// </summary>
  public string FactoryProject { get; set; } = "tests/Acceptance";

  /// <summary>
  /// Whether drafts keep examples back as hidden scenarios (REQ-038 AC10, ADR-xj9m); off by default. Off: every
  /// example is visible, no check against today's code and no step definitions are written, runs are graded by
  /// their tests alone, and a run's pull request gets no commit of feature files.
  /// </summary>
  public bool Hidden { get; set; }

  /// <summary>
  /// Whether the factory checks a draft against today's code on its own (REQ-002 AC35, ADR-mj3n).
  /// <c>null</c>: on in real mode, off in demo mode.
  /// </summary>
  public bool? AutoCheck { get; set; }

  /// <summary>How long the refinements must be quiet before the automatic check starts (REQ-002 AC35).</summary>
  public int AutoCheckQuietSeconds { get; set; } = 20;

  /// <summary>Whether the automatic check is on in <paramref name="mode"/>.</summary>
  public bool AutoCheckIn(FactoryMode mode) => Hidden && (AutoCheck ?? mode == FactoryMode.Production);
}

/// <summary>What mutation-tests a run's changed code (<c>Factory:Mutation:Tester</c>, REQ-bgg8).</summary>
public enum MutationTesterKind
{
  /// <summary>Stryker.NET from the repository's tool manifest.</summary>
  Stryker,

  /// <summary>No mutation testing on this machine: every run says "not run".</summary>
  Off,
}

/// <summary>The <c>Factory:Retention</c> section: when the files of ended runs are removed (REQ-h8t7, ADR-v68r).</summary>
public sealed class RetentionOptions
{
  /// <summary>
  /// The days a run's context bundle, trajectory and evidence bundle are kept after the run ended; 0 or less keeps
  /// them for ever.
  /// </summary>
  public int Days { get; set; }
}

/// <summary>The <c>Factory:Mutation</c> section: how Stryker.NET runs in the verification checkout (REQ-bgg8 AC2).</summary>
public sealed class MutationOptions
{
  public MutationTesterKind Tester { get; set; } = MutationTesterKind.Stryker;

  /// <summary>The command, without a shell; the factory adds the options. The checkout's tool manifest is restored first.</summary>
  public string Command { get; set; } = "dotnet stryker";

  /// <summary>Repository-relative folder of the test project Stryker runs in; it mutates the project that one references.</summary>
  public string Project { get; set; } = "tests/Acme.Thermostat.Tests";

  /// <summary>How long one mutation test may take before it counts as not run.</summary>
  public TimeSpan Timeout { get; set; } = TimeSpan.FromMinutes(20);
}
