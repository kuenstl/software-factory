using System.Diagnostics.CodeAnalysis;
using Factory.Core;

namespace Factory.Web.Hosting;

/// <summary>
/// A repository as a person copies it from the browser or from <c>git clone</c> (REQ-017 AC5.2, ADR-0059):
/// the one address the first-run wizard asks for per repository. It names the system, the repository
/// and the addresses of that system, so the wizard asks for no API endpoint.
/// </summary>
/// <param name="System">GitHub (github.com or an Enterprise Server) or Bitbucket Data Center.</param>
/// <param name="Owner">GitHub: the user or organisation. Bitbucket: the project key.</param>
/// <param name="ApiUrl">GitHub: the REST API (<c>https://api.github.com</c>, or <c>https://HOST/api/v3</c>). Bitbucket: the base URL of the server.</param>
/// <param name="GitUrl">GitHub only: where git clones from. Empty for Bitbucket.</param>
public sealed record RepositoryUrl(SourceControlSystem System, string Owner, string Name, string ApiUrl, string GitUrl)
{
  /// <summary>The page of the repository in a browser; <see cref="TryParse"/> reads it back.</summary>
  public string BrowserUrl => System == SourceControlSystem.GitHub
    ? $"{GitUrl}/{Owner}/{Name}"
    : $"{ApiUrl}/projects/{Owner}/repos/{Name}";

  /// <summary>
  /// Where git clones from over https: GitHub <c>{git}/{owner}/{name}.git</c>, Bitbucket Data Center
  /// <c>{base}/scm/{project}/{name}.git</c> with the project key in lower case, as
  /// <c>BitbucketClient.CloneUrl</c> builds it. A <c>git@</c> address is looked up at this address too.
  /// </summary>
  public string CloneUrl => System == SourceControlSystem.GitHub
    ? $"{GitUrl}/{Owner}/{Name}.git"
    : $"{ApiUrl}/scm/{Owner.ToLowerInvariant()}/{Name}.git";

  /// <summary>
  /// Reads <c>https://github.com/owner/repo</c>, with or without <c>.git</c> or a page below it,
  /// <c>git@github.com:owner/repo.git</c>, a Bitbucket Data Center clone address
  /// (<c>https://HOST[/context]/scm/PROJECT/repo.git</c>) or its browser address
  /// (<c>https://HOST[/context]/projects/PROJECT/repos/repo/...</c>). Any other host with
  /// <c>owner/repo</c> is a GitHub Enterprise Server.
  /// </summary>
  /// <param name="problem">Why <paramref name="text"/> is not a repository address, in words for the wizard.</param>
  public static bool TryParse(string? text, [NotNullWhen(true)] out RepositoryUrl? result, out string problem)
  {
    result = null;
    problem = "";
    var value = text?.Trim();
    if (string.IsNullOrEmpty(value))
    {
      problem = "is empty";
      return false;
    }

    if (!TrySplit(value, out var authority, out var segments))
    {
      problem = $"must be the https:// address of a repository, as the browser shows it (is '{value}')";
      return false;
    }

    var host = authority.Split(':')[0];
    if (host.Equals("bitbucket.org", StringComparison.OrdinalIgnoreCase))
    {
      problem = "is a Bitbucket Cloud address; the factory works with Bitbucket Data Center or GitHub";
      return false;
    }

    return (!IsDotCom(host) && TryBitbucket(authority, segments, out result)) || TryGitHub(authority, host, segments, out result)
      || Fail($"must name an owner and a repository, like https://github.com/owner/repo (is '{value}')", out problem);
  }

  private static bool Fail(string text, out string problem)
  {
    problem = text;
    return false;
  }

  // https://HOST[:port]/a/b and git@HOST:a/b.git; the scp form has no port.
  private static bool TrySplit(string value, out string authority, out string[] segments)
  {
    authority = "";
    segments = [];
    string path;
    if (value.StartsWith("git@", StringComparison.Ordinal) && value.IndexOf(':') is var colon and > 4 && !value.Contains("://"))
    {
      authority = value[4..colon];
      path = value[(colon + 1)..];
    }
    else if (Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps && uri.UserInfo.Length == 0)
    {
      authority = uri.Authority;
      path = uri.AbsolutePath;
    }
    else
    {
      return false;
    }

    segments = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
    return authority.Length > 0;
  }

  private static bool TryBitbucket(string authority, string[] segments, out RepositoryUrl? result)
  {
    result = null;
    var scm = Array.IndexOf(segments, "scm");
    var projects = Array.IndexOf(segments, "projects");
    var (at, repo) = scm >= 0 && segments.Length >= scm + 3
      ? (scm, scm + 2)
      : projects >= 0 && segments.Length >= projects + 4 && segments[projects + 2] == "repos"
        ? (projects, projects + 3)
        : (-1, -1);
    if (at < 0)
    {
      return false;
    }

    var context = string.Concat(segments.Take(at).Select(s => "/" + s));
    result = new RepositoryUrl(SourceControlSystem.Bitbucket, segments[at + 1], StripGit(segments[repo]), $"https://{authority}{context}", "");
    return true;
  }

  private static bool TryGitHub(string authority, string host, string[] segments, out RepositoryUrl? result)
  {
    result = null;
    if (segments.Length < 2)
    {
      return false;
    }

    result = IsDotCom(host)
      ? new RepositoryUrl(SourceControlSystem.GitHub, segments[0], StripGit(segments[1]), RealModeReadiness.GitHubDotComApi, "https://github.com")
      : new RepositoryUrl(SourceControlSystem.GitHub, segments[0], StripGit(segments[1]), $"https://{authority}/api/v3", $"https://{authority}");
    return true;
  }

  private static bool IsDotCom(string host) =>
    host.Equals("github.com", StringComparison.OrdinalIgnoreCase) || host.Equals("www.github.com", StringComparison.OrdinalIgnoreCase);

  private static string StripGit(string name) => name.EndsWith(".git", StringComparison.OrdinalIgnoreCase) ? name[..^4] : name;
}
