using System.Net;
using System.Security.Claims;
using System.Text.Encodings.Web;
using Factory.Core;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace Factory.Web.Hosting;

/// <summary>
/// Demo mode only (REQ-001 AC3): every request from this machine is signed in as the fixed
/// dev user from <see cref="FactoryOptions.DemoUser"/>. A request from another machine is not
/// signed in and gets 401 (ADR-0018): demo mode can run real agents (the Copilot executor), so
/// it must not be open to the network. Real mode refuses this hosting (REQ-031): it signs in
/// with the desktop token, and on a server with Windows authentication (REQ-018).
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
    if (!IsLocal(Context.Connection.RemoteIpAddress))
    {
      return Task.FromResult(AuthenticateResult.NoResult());
    }

    var identity = new ClaimsIdentity([new Claim(ClaimTypes.Name, factory.Value.DemoUser)], SchemeName);
    var ticket = new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName);
    return Task.FromResult(AuthenticateResult.Success(ticket));
  }

  /// <summary>Loopback, or no address at all (an in-process test server).</summary>
  public static bool IsLocal(IPAddress? remote) =>
    remote is null || IPAddress.IsLoopback(remote.IsIPv4MappedToIPv6 ? remote.MapToIPv4() : remote);
}
