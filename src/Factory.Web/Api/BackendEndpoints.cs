using Factory.Core;
using Microsoft.Extensions.Options;

namespace Factory.Web.Api;

/// <summary>The desktop app's "Stop backend" (REQ-017 AC6): only a desktop backend can be stopped this way.</summary>
internal static class BackendEndpoints
{
  public static void MapBackendEndpoints(this RouteGroupBuilder api) =>
    api.MapPost("/backend/stop", (IOptions<FactoryOptions> options, IHostApplicationLifetime lifetime) =>
    {
      if (options.Value.Hosting != FactoryHosting.Desktop)
      {
        return Results.NotFound();
      }

      // The host stops as on Ctrl+C: running runs are marked interrupted at the next start (REQ-004).
      lifetime.StopApplication();
      return Results.Accepted();
    });
}
