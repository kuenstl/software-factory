namespace Factory.Core;

/// <summary>How the orchestrator is wired (REQ-001).</summary>
public enum FactoryMode
{
  /// <summary>All external systems are in-memory fakes, the executor is the FakeExecutor, a fixed dev user is signed in.</summary>
  Demo,

  /// <summary>Real Jira, Bitbucket and TeamCity, Windows authentication (milestones 2 and 9).</summary>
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

  /// <summary>A Windows Service on a team server with Windows authentication (REQ-018, not implemented yet).</summary>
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

  /// <summary>Whether the night scheduler ticks on its own (REQ-004). Tests turn it off and tick by hand.</summary>
  public bool SchedulerEnabled { get; set; } = true;

  /// <summary>The Jira project whose tickets the factory works on.</summary>
  public string JiraProjectKey { get; set; } = "ACME";

  /// <summary>
  /// Where the repository the agents change is hosted (REQ-031): <see cref="SourceControlSystem.Bitbucket"/>
  /// (default, <c>Factory:Bitbucket</c>) or <see cref="SourceControlSystem.GitHub"/> (<c>Factory:GitHub</c>).
  /// Demo mode always uses the in-memory fake.
  /// </summary>
  public SourceControlSystem SourceControl { get; set; } = SourceControlSystem.Bitbucket;

  /// <summary>
  /// The repository the agents change: on Bitbucket the project key and repository slug, on GitHub the
  /// owner (user or organisation) and repository name.
  /// </summary>
  public string BitbucketProjectKey { get; set; } = "ACME";

  public string BitbucketRepositorySlug { get; set; } = "thermostat";

  /// <summary>
  /// The built web UI (REQ-020), served at the root: the output of <c>npm run build</c> in
  /// <c>ui/</c>. Relative to the content root or absolute.
  /// </summary>
  public string UiDirectory { get; set; } = "wwwroot/ui";

  /// <summary>The user name signed in in demo mode.</summary>
  public string DemoUser { get; set; } = "demo.developer";
}

/// <summary>The systems that can host the repository the agents change (<c>Factory:SourceControl</c>, REQ-031).</summary>
public enum SourceControlSystem
{
  /// <summary>Bitbucket Data Center (REQ-015).</summary>
  Bitbucket,

  /// <summary>github.com or GitHub Enterprise Server.</summary>
  GitHub,
}
