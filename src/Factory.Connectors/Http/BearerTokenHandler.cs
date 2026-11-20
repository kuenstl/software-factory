using System.Net.Http.Headers;
using Factory.Core.Secrets;

namespace Factory.Connectors.Http;

/// <summary>
/// Adds <c>Authorization: Bearer &lt;token&gt;</c> to every request (QUAL-005).
/// Jira DC personal access tokens, Bitbucket DC HTTP access tokens and
/// TeamCity access tokens all use this header (docs/api-notes.md). The token
/// is fetched per request, so a rotated secret takes effect without a
/// restart, and it is never logged.
/// </summary>
public sealed class BearerTokenHandler(ISecretProvider secrets, string secretName) : DelegatingHandler
{
  protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
  {
    var token = await secrets.GetSecretAsync(secretName, cancellationToken);
    request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
    return await base.SendAsync(request, cancellationToken);
  }
}
