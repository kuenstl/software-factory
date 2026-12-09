using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Factory.Tests.Support;

/// <summary>
/// Stands in for Windows authentication (Negotiate) in the server hosting tests (REQ-018): there is no
/// domain on the test machine. The request names the user and their groups; the groups become role
/// claims, as the groups of a <c>WindowsPrincipal</c> answer <c>IsInRole</c>. No header is anonymous.
/// </summary>
public sealed class TestWindowsSignIn(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
  : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
  public const string SchemeName = "TestWindows";
  public const string UserHeader = "X-Test-Windows-User";
  public const string GroupsHeader = "X-Test-Windows-Groups";

  protected override Task<AuthenticateResult> HandleAuthenticateAsync()
  {
    if (!Request.Headers.TryGetValue(UserHeader, out var user))
    {
      return Task.FromResult(AuthenticateResult.NoResult());
    }

    var claims = new List<Claim> { new(ClaimTypes.Name, user.ToString()) };
    claims.AddRange(Request.Headers[GroupsHeader].ToString().Split(',', StringSplitOptions.RemoveEmptyEntries).Select(g => new Claim(ClaimTypes.Role, g)));
    var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, SchemeName));
    return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(principal, SchemeName)));
  }
}
