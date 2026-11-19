using Factory.Core;
using Factory.Web.Components;
using Factory.Web.Hosting;
using Microsoft.AspNetCore.Authorization;

var builder = WebApplication.CreateBuilder(args);

var mode = builder.Configuration.GetValue(FactoryOptions.Section + ":" + nameof(FactoryOptions.Mode), FactoryMode.Demo);
builder.Services.AddFactoryCore(builder.Configuration, builder.Environment.ContentRootPath);
switch (mode)
{
  case FactoryMode.Demo:
    builder.Services.AddFactoryDemo();
    break;
  default:
    // UNIMPLEMENTED: real connectors arrive in milestone 2, Windows authentication and secrets in milestone 9.
    throw new InvalidOperationException(
      $"Factory:Mode={mode} is not available yet. Only Demo mode is implemented (milestone 1).");
}

// Every page and endpoint needs a signed-in user unless it says otherwise.
builder.Services.AddAuthorizationBuilder()
  .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());
builder.Services.AddCascadingAuthenticationState();

builder.Services.AddRazorComponents()
  .AddInteractiveServerComponents();

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
  app.UseExceptionHandler("/Error", createScopeForErrors: true);
}

app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();

app.MapStaticAssets().AllowAnonymous();
app.MapGet("/healthz", () => Results.Text("ok")).AllowAnonymous();
app.MapRazorComponents<App>()
  .AddInteractiveServerRenderMode();

await app.InitializeFactoryAsync();
app.Run();

/// <summary>Entry point; public so integration tests can host the app.</summary>
public partial class Program;
