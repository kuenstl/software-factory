using Factory.Core;
using Microsoft.Extensions.Options;

namespace Factory.Web.Api;

/// <summary>The desktop app's "Stop backend" (REQ-017 AC6): only a desktop backend can be stopped this way.</summary>
internal static class BackendEndpoints
{
  public static void MapBackendEndpoints(this RouteGroupBuilder api) =>
    api.MapPost("/backend/stop", (HttpContext context, IOptions<FactoryOptions> options, IHostApplicationLifetime lifetime) =>
    {
      if (options.Value.Hosting != FactoryHosting.Desktop)
      {
        return Results.NotFound();
      }

      // The host stops as on Ctrl+C: running runs are marked interrupted at the next start (REQ-004).
      // Only once the 202 is sent: stopping from inside the request let the host shut down and
      // dispose its services while this request was still being answered, which then failed with 500.
      context.Response.OnCompleted(() =>
      {
        lifetime.StopApplication();
        return Task.CompletedTask;
      });
      return Results.Accepted();
    });
}
