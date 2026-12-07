using Factory.Connectors.Http;

namespace Factory.Connectors.GitHub;

/// <summary>
/// <c>Factory:GitHub</c> (REQ-017): github.com (or another GitHub at <see cref="ConnectorOptions.BaseUrl"/>),
/// the repository, the Projects board and the Actions workflow. The token comes from the secret
/// <c>github-token</c>, never from configuration.
/// </summary>
public sealed class GitHubOptions : ConnectorOptions
{
  public const string Section = "Factory:GitHub";

  public GitHubOptions()
  {
    BaseUrl = "https://api.github.com";
    TokenSecret = "github-token";
  }

  /// <summary>The GraphQL endpoint (Projects boards have no REST API).</summary>
  public string GraphQlUrl { get; set; } = "https://api.github.com/graphql";

  /// <summary>Where repositories are cloned from: <c>&lt;GitUrl&gt;/&lt;owner&gt;/&lt;repo&gt;.git</c>.</summary>
  public string GitUrl { get; set; } = "https://github.com";

  /// <summary>The user for git over HTTPS; the token is the password. <c>x-access-token</c> fits app installation tokens.</summary>
  public string GitUser { get; set; } = "x-access-token";

  public string Owner { get; set; } = "";

  public string Repository { get; set; } = "";

  /// <summary>Ticket keys are <c>&lt;KeyPrefix&gt;-&lt;issue number&gt;</c>; default the repository name in capitals.</summary>
  public string? KeyPrefix { get; set; }

  public string Prefix => string.IsNullOrWhiteSpace(KeyPrefix) ? Repository.ToUpperInvariant() : KeyPrefix;

  public GitHubProjectOptions Project { get; set; } = new();

  public string CommitterName { get; set; } = "Software Factory";

  public string CommitterEmail { get; set; } = "software-factory@localhost";

  /// <summary>The settings that must be there; startup names the first missing one (REQ-018 AC3).</summary>
  public void Validate()
  {
    BaseUri("GitHub");
    foreach (var (name, value) in new[] { ("Owner", Owner), ("Repository", Repository) })
    {
      if (string.IsNullOrWhiteSpace(value))
      {
        throw new InvalidOperationException($"Factory:GitHub:{name} is required");
      }
    }

    foreach (var (name, url) in new[] { ("GraphQlUrl", GraphQlUrl), ("GitUrl", GitUrl) })
    {
      if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
      {
        throw new InvalidOperationException($"Factory:GitHub:{name} must be an absolute https:// URL (is '{url}')");
      }
    }
  }
}

/// <summary>The Projects (v2) board whose Status column decides what the factory works on.</summary>
public sealed class GitHubProjectOptions
{
  /// <summary>The board's owner (an organisation or a user); default the repository owner.</summary>
  public string? Owner { get; set; }

  /// <summary><c>organization</c> or <c>user</c>.</summary>
  public string OwnerType { get; set; } = "organization";

  /// <summary>The project's number, as in its URL.</summary>
  public int Number { get; set; }

  /// <summary>The single-select field that holds the column.</summary>
  public string StatusField { get; set; } = "Status";

  /// <summary>Columns whose issues are tickets for the factory.</summary>
  public List<string> PickUp { get; set; } = ["Todo"];

  /// <summary>Where an approved refinement's card goes; empty: no move.</summary>
  public string Refined { get; set; } = "Ready";

  /// <summary>Where the card goes when the factory opened its pull request; empty: no move.</summary>
  public string InReview { get; set; } = "In review";
}
