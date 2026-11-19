using Factory.Connectors.Http;

namespace Factory.Connectors.Bitbucket;

/// <summary>The <c>Factory:Bitbucket</c> configuration section. Customer-specific.</summary>
public sealed class BitbucketOptions : ConnectorOptions
{
  public const string Section = "Factory:Bitbucket";

  public BitbucketOptions()
  {
    TokenSecret = "bitbucket-token";
  }

  /// <summary>Page size for list calls (Bitbucket's default is 25).</summary>
  public int PageSize { get; set; } = 100;

  /// <summary>Committer name of the commits the orchestrator pushes.</summary>
  public string CommitterName { get; set; } = "Software Factory";

  /// <summary>Committer e-mail of the commits the orchestrator pushes.</summary>
  public string CommitterEmail { get; set; } = "software-factory@localhost";
}
