using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace Factory.Web.Hosting.Desktop;

/// <summary>
/// Desktop hosting (REQ-017 AC3, ADR-0020): a request from this machine with
/// <c>Authorization: Bearer &lt;token&gt;</c> of this start is signed in as the user the backend runs
/// as, whom the audit log then names. Any other request is not signed in and gets 401.
/// </summary>
public sealed class DesktopTokenHandler(
  IOptionsMonitor<AuthenticationSchemeOptions> options,
  ILoggerFactory logger,
  UrlEncoder encoder,
  DesktopSession session)
  : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
  public const string SchemeName = "DesktopToken";

  private const string Bearer = "Bearer ";

  protected override Task<AuthenticateResult> HandleAuthenticateAsync()
  {
    string? header = Request.Headers.Authorization;
    if (!DemoAuthenticationHandler.IsLocal(Context.Connection.RemoteIpAddress)
      || header is null
      || !header.StartsWith(Bearer, StringComparison.OrdinalIgnoreCase)
      || !session.Accepts(header[Bearer.Length..].Trim()))
    {
      return Task.FromResult(AuthenticateResult.NoResult());
    }

    var identity = new ClaimsIdentity([new Claim(ClaimTypes.Name, Environment.UserName)], SchemeName);
    return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName)));
  }
}
