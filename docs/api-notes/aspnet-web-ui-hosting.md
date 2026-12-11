# ASP.NET Core hosting of the web UI (ADR-0028)

Checked against the ASP.NET Core 10 reference docs (learn.microsoft.com, `Microsoft.AspNetCore.Builder`
and `Microsoft.Extensions.DependencyInjection`) and compiled with warnings as errors:
`IServiceCollection.AddProblemDetails()` with `IApplicationBuilder.UseExceptionHandler()` (no path)
writes an unhandled exception as problem details; `UseStaticFiles(StaticFileOptions)` with
`FileProvider` and no `RequestPath` serves the built UI at the root; the route
`/{**path:nonfile}` is a catch-all that skips paths with a file extension, and literal
routes (`/api/...`, `/healthz`, the bundle links) take precedence over it. Tried in the web tests
(`Web/WebUiTests`): an unknown `/api` path is 404, not `index.html`.

bUnit (ADR-0025) left with the Blazor pages.
