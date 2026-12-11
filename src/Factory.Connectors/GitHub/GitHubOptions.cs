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
  /// GitHub Issues as the issue tracker (REQ-039): the prefix of the ticket keys, e.g. <c>WEBSHOP</c> for
  /// <c>WEBSHOP-42</c>. Empty means the issue repository's name in capitals, without other characters.
  /// </summary>
  public string? IssueKeyPrefix { get; set; }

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
