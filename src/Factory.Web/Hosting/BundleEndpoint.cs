using Factory.Core.Audit;
using Factory.Core.Execution;

namespace Factory.Web.Hosting;

/// <summary>
/// <c>GET /factory/bundles/{token}</c>: where a TeamCity build downloads its bundle (REQ-014 AC2).
/// No sign-in: the one-time, short-lived token is the credential. A used, expired or unknown
/// token gets 404, and every attempt is audited.
/// </summary>
public static class BundleEndpoint
{
  public const string Path = "/factory/bundles/{token}";

  public const string Actor = "teamcity-agent";

  public static IEndpointRouteBuilder MapBundleLinks(this IEndpointRouteBuilder app)
  {
    app.MapGet(Path, async (string token, BundleLinks links, IAuditLog audit, HttpContext http) =>
    {
      http.Response.Headers.CacheControl = "no-store";
      var from = http.Connection.RemoteIpAddress?.ToString() ?? "unknown";
      var bundle = links.Redeem(token);
      if (bundle is null)
      {
        await audit.RecordAsync(Actor, "bundle.refused", "bundle link", $"used, expired or unknown; from {from}");
        return Results.NotFound();
      }

      await audit.RecordAsync(Actor, "bundle.download", $"run {bundle.RunId}", $"from {from}");
      return Results.File(bundle.Zip, "application/zip", $"run-{bundle.RunId}.zip");
    }).AllowAnonymous();
    return app;
  }
}
