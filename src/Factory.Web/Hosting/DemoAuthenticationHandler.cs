using System.Security.Claims;
using System.Text.Encodings.Web;
using Factory.Core;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace Factory.Web.Hosting;

/// <summary>
/// Demo mode only (REQ-001 AC3): every request is signed in as the fixed
/// dev user from <see cref="FactoryOptions.DemoUser"/>. Production uses
/// Windows authentication restricted to an AD group (milestone 9).
/// </summary>
public sealed class DemoAuthenticationHandler(
  IOptionsMonitor<AuthenticationSchemeOptions> options,
  ILoggerFactory logger,
  UrlEncoder encoder,
  IOptions<FactoryOptions> factory)
  : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
  public const string SchemeName = "Demo";

  protected override Task<AuthenticateResult> HandleAuthenticateAsync()
  {
    var identity = new ClaimsIdentity([new Claim(ClaimTypes.Name, factory.Value.DemoUser)], SchemeName);
    var ticket = new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName);
    return Task.FromResult(AuthenticateResult.Success(ticket));
  }
}
