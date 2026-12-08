using Factory.Core;
using Microsoft.Extensions.Options;

namespace Factory.Web.Hosting;

/// <summary>
/// Serves the built Svelte UI (REQ-020, ADR-0019, ADR-0028) at the root. Its files need no
/// sign-in: the shell holds no data, and every API call it makes does. A path without a file
/// extension answers with <c>index.html</c>, so a deep link such as <c>/audit</c> opens the
/// right page; a missing file stays a 404, and so does every path under <c>/api</c>.
/// </summary>
public static class WebUi
{
  /// <summary>Serves the UI's files; call before authentication, like the other static files.</summary>
  public static WebApplication UseWebUi(this WebApplication app)
  {
    // The folder may appear after the start (npm run build while the backend runs): serve it then.
    var files = new LateDirectoryFileProvider(Directory(app));
    app.Lifetime.ApplicationStopped.Register(files.Dispose);
    app.UseStaticFiles(new StaticFileOptions { FileProvider = files });
    return app;
  }

  /// <summary>
  /// Answers every page route with the UI's <c>index.html</c>. The route is a catch-all, so the
  /// API, <c>/healthz</c> and the bundle links, which are more specific, win.
  /// </summary>
  public static IEndpointRouteBuilder MapWebUi(this WebApplication app)
  {
    var index = Path.Combine(Directory(app), "index.html");
    app.MapGet("/{**path:nonfile}", () => File.Exists(index)
        ? Results.File(index, "text/html; charset=utf-8")
        : Results.Problem($"The web UI is not built: run 'npm ci' and 'npm run build' in ui/ ({index} is missing).", statusCode: StatusCodes.Status404NotFound))
      .AllowAnonymous();
    return app;
  }

  private static string Directory(WebApplication app) =>
    Path.GetFullPath(app.Services.GetRequiredService<IOptions<FactoryOptions>>().Value.UiDirectory, app.Environment.ContentRootPath);
}
