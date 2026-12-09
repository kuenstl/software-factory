using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.HostFiltering;

namespace Factory.Web.Hosting.Desktop;

/// <summary>
/// <c>Factory:Hosting=Desktop</c> (REQ-017 AC3, AC4, AC8; ADR-0020, ADR-0030): the backend the desktop
/// app starts. It listens on <c>127.0.0.1</c> on a free port, needs this start's token on every API
/// call, refuses a <c>Host</c> other than <c>localhost</c> or <c>127.0.0.1</c> (DNS rebinding), and
/// runs at most once per user. The webview loads the UI from the backend, so there is no CORS.
/// </summary>
public static class DesktopHosting
{
  /// <summary>The only <c>Host</c> names the desktop backend answers.</summary>
  public static readonly string[] AllowedHosts = ["localhost", "127.0.0.1"];

  public static WebApplicationBuilder AddDesktopHosting(this WebApplicationBuilder builder, string configuredStateDirectory)
  {
    var stateDirectory = StateDirectory.Create(StateDirectory.Resolve(configuredStateDirectory));
    // First, so a second backend stops before it touches the database.
    var held = BackendLock.Acquire(stateDirectory);

    builder.WebHost.UseUrls("http://127.0.0.1:0");
    builder.Services.Configure<HostFilteringOptions>(o =>
    {
      o.AllowedHosts = AllowedHosts;
      o.AllowEmptyHosts = false;
    });

    var session = DesktopSession.Start();
    builder.Services.AddSingleton(session);
    // Registered with a factory, so the container disposes it, and the lock is released, on stop.
    builder.Services.AddSingleton(_ => held);
    builder.Services.AddHostedService(sp => ActivatorUtilities.CreateInstance<BackendFile>(sp, stateDirectory));
    builder.Services.AddAuthentication(DesktopTokenHandler.SchemeName)
      .AddScheme<AuthenticationSchemeOptions, DesktopTokenHandler>(DesktopTokenHandler.SchemeName, null);
    return builder;
  }
}
