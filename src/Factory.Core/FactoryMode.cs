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
  /// The local git repository the orchestrator keeps in sync with Bitbucket (ADR-0010). Agents read
  /// it for the impact analysis and executors clone from it. The default is the demo repository.
  /// </summary>
  public string SourceRepository { get; set; } = "../../samples/demo-repo";

  /// <summary>
  /// The SID of the account the service runs as (the gMSA). Files the factory restricts keep it,
  /// also when an operator writes them with the <c>secrets</c> command (Windows only).
  /// </summary>
  public string? ServiceAccountSid { get; set; }

  /// <summary>The SID of the operators' group, which keeps access to the data folder and the secrets (Windows only).</summary>
  public string? OperatorsGroupSid { get; set; }

  /// <summary>The branch runs start from and pull requests target.</summary>
  public string BaseBranch { get; set; } = "main";

  /// <summary>Whether the night scheduler ticks on its own (REQ-004). Tests turn it off and tick by hand.</summary>
  public bool SchedulerEnabled { get; set; } = true;

  /// <summary>The Jira project whose tickets the factory works on.</summary>
  public string JiraProjectKey { get; set; } = "ACME";

  /// <summary>The Bitbucket project and repository the agents change.</summary>
  public string BitbucketProjectKey { get; set; } = "ACME";

  public string BitbucketRepositorySlug { get; set; } = "thermostat";

  /// <summary>Which provider serves tickets and code (REQ-018).</summary>
  public ProvidersOptions Providers { get; set; } = new();

  /// <summary>
  /// The repository the agents change, whichever provider holds it: the Bitbucket project and
  /// slug, or the GitHub owner and repository (set from <c>Factory:GitHub</c> when Code is GitHub).
  /// </summary>
  public Ports.RepositoryRef Repository => Providers.Code == CodeProvider.GitHub && CodeOwner is not null && CodeName is not null
    ? new Ports.RepositoryRef(CodeOwner, CodeName)
    : new Ports.RepositoryRef(BitbucketProjectKey, BitbucketRepositorySlug);

  /// <summary>The GitHub owner and repository of the code, filled in from <c>Factory:GitHub</c>.</summary>
  public string? CodeOwner { get; set; }

  public string? CodeName { get; set; }

  /// <summary>The user name signed in in demo mode.</summary>
  public string DemoUser { get; set; } = "demo.developer";
}

/// <summary><c>Factory:Providers</c> (REQ-018): which built-in provider serves each system.</summary>
public sealed class ProvidersOptions
{
  public TicketProvider Tickets { get; set; } = TicketProvider.Jira;

  public CodeProvider Code { get; set; } = CodeProvider.Bitbucket;
}

public enum TicketProvider
{
  Jira,
  GitHub,
}

public enum CodeProvider
{
  Bitbucket,
  GitHub,
}
