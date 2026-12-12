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

  /// <summary>
  /// The longest pull request description the factory sends; a longer run report is cut (REQ-015 AC8).
  /// UNVERIFIED: the spec gives no limit; Atlassian's BSERV-14135 names 32768 characters, so the default stays below it.
  /// </summary>
  public int MaxDescriptionLength { get; set; } = 32000;

  /// <summary>Bitbucket's HTTP access tokens go to git as bearer header (docs/api-notes/bitbucket.md).</summary>
  public override string GitAuthorization(string token) => "Bearer " + token;
}
