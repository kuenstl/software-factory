using System.Text.Json.Serialization;
using Factory.Core.Configuration;
using Factory.Core.Ports;
using Factory.Web.Hosting;

namespace Factory.Web.Api;

/// <summary>
/// The factory's JSON API under <c>/api</c> (REQ-019, ADR-0019): what the web UI and the desktop
/// app read and do. Every endpoint needs a signed-in user (the fallback policy). Writes
/// need the <see cref="RequestHeader"/> header, which a cross-site form or link cannot send.
/// </summary>
public static class FactoryApi
{
  /// <summary>Required on every write. A browser sends it cross-site only after a CORS preflight, which the API never allows.</summary>
  public const string RequestHeader = "X-Factory-Request";

  /// <summary>Serialize enums by name, so clients read <c>"Approved"</c>, not <c>2</c>.</summary>
  public static IServiceCollection AddFactoryApi(this IServiceCollection services)
  {
    services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
    services.AddSingleton<TicketQueries>();
    services.AddSingleton<RunQueries>();
    return services;
  }

  public static IEndpointRouteBuilder MapFactoryApi(this IEndpointRouteBuilder app)
  {
    var api = app.MapGroup("/api")
      .RequireAuthorization()
      .AddEndpointFilter(RequireHeaderOnWrites)
      .AddEndpointFilter(ProblemsAsStatusCodes);
    api.MapOverviewEndpoints();
    api.MapRefinementEndpoints();
    api.MapPlanEndpoints();
    api.MapRunEndpoints();
    api.MapReviewEndpoints();
    api.MapFactoryEndpoints();
    api.MapEventEndpoints();
    api.MapBackendEndpoints();
    // An unknown API path is a 404, never the UI's fallback page.
    api.Map("{**rest}", () => Results.NotFound());
    return app;
  }

  /// <summary>The signed-in user's name, recorded in the audit log.</summary>
  public static string UserOf(HttpContext context) => context.User.Identity?.Name ?? "unknown";

  /// <summary>For a read that is audited (a run's evidence bundle): it needs the <see cref="RequestHeader"/> header like a write.</summary>
  internal static async ValueTask<object?> RequireHeader(EndpointFilterInvocationContext context, EndpointFilterDelegate next) =>
    context.HttpContext.Request.Headers.ContainsKey(RequestHeader)
      ? await next(context)
      : Results.Problem($"This request needs the {RequestHeader} header.", statusCode: StatusCodes.Status400BadRequest);

  private static async ValueTask<object?> RequireHeaderOnWrites(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
  {
    var request = context.HttpContext.Request;
    if (!HttpMethods.IsGet(request.Method) && !HttpMethods.IsHead(request.Method) && !request.Headers.ContainsKey(RequestHeader))
    {
      return Results.Problem($"Writes need the {RequestHeader} header.", statusCode: StatusCodes.Status400BadRequest);
    }

    return await next(context);
  }

  // The services signal refusals with exceptions; the API turns them into problem details.
  private static async ValueTask<object?> ProblemsAsStatusCodes(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
  {
    try
    {
      return await next(context);
    }
    catch (KeyNotFoundException e)
    {
      return Results.Problem(e.Message, statusCode: StatusCodes.Status404NotFound);
    }
    catch (Exception e) when (e is RefinementRefusedException or PlanRefusedException or InvalidOperationException)
    {
      return Results.Problem(e.Message, statusCode: StatusCodes.Status409Conflict);
    }
    catch (InvalidFactoryConfigException e)
    {
      return Results.Problem(e.Message, statusCode: StatusCodes.Status409Conflict, title: "The factory configuration is invalid");
    }
    catch (ConnectorException e)
    {
      return Results.Problem(e.Message, statusCode: StatusCodes.Status502BadGateway);
    }
  }
}
