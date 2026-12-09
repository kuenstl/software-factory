using Factory.Connectors.Http;

namespace Factory.Connectors.Git;

/// <summary>
/// Extension point: what a source control connector that pushes and mirrors with git needs
/// (<see cref="GitCliPusher"/>, <see cref="GitSourceMirror"/>). Bitbucket and GitHub share it (REQ-032).
/// </summary>
public abstract class GitConnectorOptions : ConnectorOptions
{
  /// <summary>Committer name of the commits the orchestrator pushes.</summary>
  public string CommitterName { get; set; } = "Software Factory";

  /// <summary>Committer e-mail of the commits the orchestrator pushes.</summary>
  public string CommitterEmail { get; set; } = "software-factory@localhost";

  /// <summary>
  /// How many commits of the base branch a push fetches to find the run's base commit (ADR-0018):
  /// the factory pushes on the commit it verified, which may lie behind the branch's tip.
  /// </summary>
  public int BaseFetchDepth { get; set; } = 200;

  /// <summary>Time limit of every git command of a push.</summary>
  public TimeSpan GitTimeout { get; set; } = TimeSpan.FromMinutes(10);

  /// <summary>
  /// Git settings for pushes, e.g. <c>http.proxy</c> or <c>http.sslCAInfo</c>. Git reads no global or
  /// system configuration when it pushes (ADR-0018), so a setting the host needs is given here.
  /// </summary>
  public Dictionary<string, string> GitConfig { get; set; } = [];

  /// <summary>
  /// The value of the <c>Authorization</c> header git sends to the remote with <paramref name="token"/>,
  /// in the form the system documents for git over HTTPS (docs/api-notes.md).
  /// </summary>
  public abstract string GitAuthorization(string token);
}
