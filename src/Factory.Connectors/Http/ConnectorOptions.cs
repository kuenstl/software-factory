namespace Factory.Connectors.Http;

/// <summary>What every REST connector needs: where the system is and which secret holds its token.</summary>
public abstract class ConnectorOptions
{
  /// <summary>The server's base URL, e.g. <c>https://jira.example.com</c> (with context path, if any). HTTPS only (QUAL-010).</summary>
  public string BaseUrl { get; set; } = "";

  /// <summary>The name of the secret that holds the token (see <c>ISecretProvider</c>), never the token itself.</summary>
  public string TokenSecret { get; set; } = "";

  /// <summary>The base URL with a trailing slash, so relative request paths keep the context path.</summary>
  /// <exception cref="InvalidOperationException">The URL is missing, relative or not HTTPS.</exception>
  public Uri BaseUri(string system)
  {
    if (!Uri.TryCreate(BaseUrl, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
    {
      throw new InvalidOperationException($"Factory:{system}:BaseUrl must be an absolute https:// URL (is '{BaseUrl}')");
    }

    return new Uri(uri.AbsoluteUri.TrimEnd('/') + "/");
  }
}
