namespace Factory.Core;

/// <summary>How the orchestrator is wired (REQ-001).</summary>
public enum FactoryMode
{
  /// <summary>All external systems are in-memory fakes, the executor is the FakeExecutor, a fixed dev user is signed in.</summary>
  Demo,

  /// <summary>Real Jira, Bitbucket and TeamCity, Windows authentication (milestones 2 and 9).</summary>
  Production,
}

/// <summary>The <c>Factory</c> section of the configuration.</summary>
public class FactoryOptions
{
  public const string Section = "Factory";

  public FactoryMode Mode { get; set; } = FactoryMode.Demo;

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

  /// <summary>The Bitbucket project and repository the agents change.</summary>
  public string BitbucketProjectKey { get; set; } = "ACME";

  public string BitbucketRepositorySlug { get; set; } = "thermostat";

  /// <summary>
  /// The built web UI (REQ-020), served under <c>/ui/</c>: the output of <c>npm run build</c> in
  /// <c>ui/</c>. Relative to the content root or absolute.
  /// </summary>
  public string UiDirectory { get; set; } = "wwwroot/ui";

  /// <summary>The user name signed in in demo mode.</summary>
  public string DemoUser { get; set; } = "demo.developer";
}
