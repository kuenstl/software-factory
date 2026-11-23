using Factory.Core;
using Factory.Web.Components;
using Factory.Web.Hosting;
using Factory.Web.Secrets;
using Microsoft.AspNetCore.Authorization;

// `Factory.Web secrets set|list|remove …` manages the protected secrets file, then exits.
if (args.Length > 0 && args[0] == "secrets")
{
  var tool = WebApplication.CreateBuilder();
  var typed = !Console.IsInputRedirected;
  return await SecretsCommand.RunAsync(args[1..], tool.Configuration, tool.Environment, typed ? new HiddenConsoleReader() : Console.In, Console.Out, prompt: typed);
}

// A Windows service starts in System32: its content root (App_Data, factory/) is the app's folder.
var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
  Args = args,
  ContentRootPath = Microsoft.Extensions.Hosting.WindowsServices.WindowsServiceHelpers.IsWindowsService() ? AppContext.BaseDirectory : null,
});

// When started by the Service Control Manager it runs as a Windows service; otherwise this does nothing.
builder.Services.AddWindowsService(o => o.ServiceName = "SoftwareFactory");

var mode = builder.Configuration.GetValue(FactoryOptions.Section + ":" + nameof(FactoryOptions.Mode), FactoryMode.Demo);
builder.Services.AddFactoryCore(builder.Configuration, builder.Environment.ContentRootPath);
string? allowedGroup = null;
switch (mode)
{
  case FactoryMode.Demo:
    builder.Services.AddFactorySecrets(builder.Configuration, builder.Environment, demo: true);
    builder.Services.AddFactoryDemo();
    break;
  default:
    builder.Services.AddFactoryProduction(builder.Configuration, builder.Environment);
    allowedGroup = builder.Configuration[FactoryAuthenticationOptions.Section + ":" + nameof(FactoryAuthenticationOptions.AllowedGroup)];
    break;
}

// Every page and endpoint needs a signed-in user unless it says otherwise; outside demo mode a
// member of the allowed AD group (REQ-008 AC4).
var fallback = new AuthorizationPolicyBuilder().RequireAuthenticatedUser();
if (allowedGroup is not null)
{
  fallback.RequireAssertion(c => ProductionHosting.IsMember(c.User, allowedGroup));
}

builder.Services.AddAuthorizationBuilder().SetFallbackPolicy(fallback.Build());
builder.Services.AddCascadingAuthenticationState();

builder.Services.AddRazorComponents()
  .AddInteractiveServerComponents();

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
  app.UseExceptionHandler("/Error", createScopeForErrors: true);
}

if (mode != FactoryMode.Demo)
{
  app.UseHsts();
  app.UseHttpsOnly();
}

app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();

app.MapStaticAssets().AllowAnonymous();
app.MapGet("/healthz", () => Results.Text("ok")).AllowAnonymous();
app.MapBundleLinks();
app.MapRazorComponents<App>()
  .AddInteractiveServerRenderMode();

await app.InitializeFactoryAsync();
await app.RunAsync();
return 0;

/// <summary>Entry point; public so integration tests can host the app.</summary>
public partial class Program;
