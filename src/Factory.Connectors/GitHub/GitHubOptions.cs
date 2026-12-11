using System.Text;
using Factory.Connectors.Git;

namespace Factory.Connectors.GitHub;

/// <summary>
/// The <c>Factory:GitHub</c> configuration section (REQ-032, REQ-033): source control and GitHub Actions share it. <see cref="Http.ConnectorOptions.BaseUrl"/> is the
/// REST API: <c>https://api.github.com</c> for github.com, <c>https://HOSTNAME/api/v3</c> for GitHub Enterprise Server.
/// </summary>
public sealed class GitHubOptions : GitConnectorOptions
{
  public const string Section = "Factory:GitHub";

  public GitHubOptions()
  {
    BaseUrl = "https://api.github.com";
    TokenSecret = "github-token";
  }

  /// <summary>Where git clones from: <c>https://github.com</c>, or the Enterprise Server's address. HTTPS only.</summary>
  public string GitUrl { get; set; } = "https://github.com";

  /// <summary>
  /// The REST API version sent as <c>X-GitHub-Api-Version</c>: the one the docs were read for. A workflow
  /// dispatch answers with the run id in it (REQ-033); an Enterprise Server may need an older version.
  /// </summary>
  public string ApiVersion { get; set; } = "2026-03-10";

  /// <summary>Page size for list calls (GitHub's maximum is 100, its default 30).</summary>
  public int PageSize { get; set; } = 100;

  /// <summary>
  /// Where the orchestrator's GitHub token comes from (REQ-039 AC8, ADR-0053): <see cref="GitHubTokenSource.GhCli"/>
  /// (default: the GitHub CLI's sign-in, else the stored <c>github-token</c>) or <see cref="GitHubTokenSource.Store"/>.
  /// </summary>
  public GitHubTokenSource TokenSource { get; set; } = GitHubTokenSource.GhCli;

  /// <summary>The GitHub CLI to ask for the token: <c>gh</c> on the <c>PATH</c>, or a full path.</summary>
  public string GhPath { get; set; } = "gh";

  /// <summary>The account whose token <c>gh</c> gives (<c>gh auth token --user</c>); empty for the active account.</summary>
  public string? GhUser { get; set; }

  /// <summary>
  /// The key prefix of tickets from GitHub issues (REQ-039): issue 42 becomes <c>&lt;prefix&gt;-42</c>, e.g. <c>flow-42</c>.
  /// Empty means the repository's name. Normalised by <see cref="GitHubIssueKeys.Prefix"/>.
  /// </summary>
  public string IssueKeyPrefix { get; set; } = "";

  /// <summary>Which issues become tickets: <c>open</c> (default), <c>closed</c> or <c>all</c>.</summary>
  public string IssueState { get; set; } = "open";

  /// <summary>
  /// The issue type a new feature is created with (REQ-039 AC5), e.g. <c>Feature</c>; empty sends none.
  /// Issue types exist only in organisations that set them up.
  /// </summary>
  public string? FeatureIssueType { get; set; }

  /// <summary>The heading in an issue's body whose list items are its acceptance criteria (REQ-039 AC4).</summary>
  public string AcceptanceCriteriaHeading { get; set; } = "Acceptance criteria";

  /// <summary>
  /// GitHub takes a token as the HTTP password of git over HTTPS (personal access tokens and GitHub App
  /// installation tokens, the latter with the user name <c>x-access-token</c>), so git sends Basic auth.
  /// </summary>
  // UNVERIFIED: the docs show the token as user name/password pair, not this header form; not tried against GitHub.
  public override string GitAuthorization(string token) =>
    "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes("x-access-token:" + token));

  /// <summary><see cref="GitUrl"/> with a trailing slash.</summary>
  /// <exception cref="InvalidOperationException">The URL is missing, relative or not HTTPS.</exception>
  public Uri GitUri()
  {
    if (!Uri.TryCreate(GitUrl, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
    {
      throw new InvalidOperationException($"Factory:GitHub:GitUrl must be an absolute https:// URL (is '{GitUrl}')");
    }

    return new Uri(uri.AbsoluteUri.TrimEnd('/') + "/");
  }
}

/// <summary>Where the orchestrator's GitHub token comes from (<c>Factory:GitHub:TokenSource</c>, ADR-0053).</summary>
public enum GitHubTokenSource
{
  /// <summary><c>gh auth token</c> of the GitHub CLI's signed-in user; the stored <c>github-token</c> when <c>gh</c> has none.</summary>
  GhCli,

  /// <summary>Only the stored <c>github-token</c> (recommended for server hosting).</summary>
  Store,
}
