using Factory.Connectors.Git;

namespace Factory.Connectors.Bitbucket;

/// <summary>The <c>Factory:Bitbucket</c> configuration section. Customer-specific.</summary>
public sealed class BitbucketOptions : GitConnectorOptions
{
  public const string Section = "Factory:Bitbucket";

  public BitbucketOptions()
  {
    TokenSecret = "bitbucket-token";
  }

  /// <summary>Page size for list calls (Bitbucket's default is 25).</summary>
  public int PageSize { get; set; } = 100;

  /// <summary>Bitbucket's HTTP access tokens go to git as bearer header (docs/api-notes/bitbucket.md).</summary>
  public override string GitAuthorization(string token) => "Bearer " + token;
}
