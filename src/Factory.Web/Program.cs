using Factory.Core;
using Factory.Web.Api;
using Factory.Web.Components;
using Factory.Web.Hosting;
using Microsoft.AspNetCore.Authorization;

// First, before any secret is read: agent code runs as this account (ADR-0018).
var hardened = ProcessHardening.Apply();

var builder = WebApplication.CreateBuilder(args);

var mode = builder.Configuration.GetValue(FactoryOptions.Section + ":" + nameof(FactoryOptions.Mode), FactoryMode.Demo);
builder.Services.AddFactoryCore(builder.Configuration, builder.Environment.ContentRootPath);
switch (mode)
{
  case FactoryMode.Demo:
    builder.Services.AddFactoryDemo();
    break;
  default:
    // The real connectors exist (AddFactoryConnectors, milestone 2); Windows authentication
    // and the production secrets providers arrive in milestone 9.
    throw new InvalidOperationException(
      $"Factory:Mode={mode} is not available yet: it needs Windows authentication and the production secrets providers (milestone 9). Only Demo mode is implemented.");
}

// Every page and endpoint needs a signed-in user unless it says otherwise.
builder.Services.AddAuthorizationBuilder()
  .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());
builder.Services.AddCascadingAuthenticationState();

builder.Services.AddFactoryApi();

builder.Services.AddRazorComponents()
  .AddInteractiveServerComponents();

var app = builder.Build();
if (OperatingSystem.IsLinux() && !hardened)
{
  app.Logger.LogWarning("The process could not be made non-dumpable; agent code running as this account can read its environment and memory (ADR-0018)");
}

if (!app.Environment.IsDevelopment())
{
  app.UseExceptionHandler("/Error", createScopeForErrors: true);
}

app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseWebUi();
app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();

app.MapStaticAssets().AllowAnonymous();
app.MapGet("/healthz", () => Results.Text("ok")).AllowAnonymous();
app.MapBundleLinks();
app.MapFactoryApi();
app.MapWebUi();
app.MapRazorComponents<App>()
  .AddInteractiveServerRenderMode();

await app.InitializeFactoryAsync();
app.Run();

/// <summary>Entry point; public so integration tests can host the app.</summary>
public partial class Program;
