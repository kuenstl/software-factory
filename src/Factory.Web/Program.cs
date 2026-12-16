using Factory.Core;
using Factory.Web.Api;
using Factory.Web.Hosting;
using Factory.Web.Hosting.Desktop;
using Factory.Web.Hosting.Server;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Hosting.WindowsServices;

// First, before any secret is read: agent code runs as this account (ADR-0018).
var hardened = ProcessHardening.Apply();

// A Windows service starts in System32; its settings and UI are next to the executable (REQ-018).
var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
  Args = args,
  ContentRootPath = WindowsServiceHelpers.IsWindowsService() ? AppContext.BaseDirectory : null,
});

// This machine's settings, written by the desktop app's first-run wizard (REQ-017 AC5, ADR-0054).
UserSettings.AddTo(builder.Configuration, builder.Environment.ContentRootPath);

// `Factory.Web secrets set <name>` stores a token instead of starting the backend (QUAL-005).
if (args is [SecretsCommand.Name, .. var command])
{
  return await SecretsCommand.RunAsync(
    SecretsCommand.Words(command), SecretsCommand.DataDirectory(builder.Configuration, builder.Environment.ContentRootPath),
    ServerOptions.KeyProtectionDescriptorOf(builder.Configuration), Console.In, Console.Out, Console.Error);
}

// `Factory.Web setup check|save|reach`: the first-run wizard's check and settings (REQ-017 AC5, REQ-031 AC6).
if (args is [SetupCommand.Name, .. var setup])
{
  return await SetupCommand.RunAsync(
    SecretsCommand.Words(setup), builder.Configuration, builder.Environment.ContentRootPath,
    ServerOptions.KeyProtectionDescriptorOf(builder.Configuration), Console.In, Console.Out, Console.Error, AgentDetection.ThisMachine());
}

var factory = builder.Configuration.GetSection(FactoryOptions.Section).Get<FactoryOptions>() ?? new FactoryOptions();

var mode = factory.Mode;
builder.Services.AddFactoryCore(builder.Configuration, builder.Environment.ContentRootPath);
switch (mode)
{
  case FactoryMode.Demo:
    builder.Services.AddFactoryDemo();
    break;
  case FactoryMode.Production:
    builder.Services.AddFactoryProduction(builder.Configuration);
    break;
  default:
    throw new InvalidOperationException($"Factory:Mode={mode} is unknown: use Demo or Production.");
}

// How the backend is reached and who is signed in (ADR-0030); orthogonal to the mode.
// Every endpoint needs a signed-in user unless it says otherwise; the UI's files do not (WebUi).
var signedIn = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build();
switch (factory.Hosting)
{
  case FactoryHosting.Laptop:
    builder.Services.AddDemoSignIn(builder.Configuration);
    break;
  case FactoryHosting.Desktop:
    builder.AddDesktopHosting(factory.StateDirectory);
    break;
  case FactoryHosting.Server:
    builder.AddServerHosting(factory);
    // On a server, signed in is not enough: only the members of the AD group get in (REQ-018 AC3).
    signedIn = ServerHosting.MembersOnly(builder.Configuration.GetSection(ServerOptions.Section).Get<ServerOptions>()!);
    break;
  default:
    throw new InvalidOperationException($"Factory:Hosting={factory.Hosting} is unknown: use Laptop, Desktop or Server.");
}

// The default policy too: `RequireAuthorization()` on the API asks for it, not for the fallback.
builder.Services.AddAuthorizationBuilder().SetDefaultPolicy(signedIn).SetFallbackPolicy(signedIn);
builder.Services.AddProblemDetails();

builder.Services.AddFactoryApi();

var app = builder.Build();
if (OperatingSystem.IsLinux() && !hardened)
{
  app.Logger.LogWarning("The process could not be made non-dumpable; agent code running as this account can read its environment and memory (ADR-0018)");
}

if (!app.Environment.IsDevelopment())
{
  // An unexpected error is problem details without its stack trace; the UI shows the title.
  app.UseExceptionHandler();
}

app.UseWebUi();
app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/healthz", () => Results.Text("ok")).AllowAnonymous();
app.MapBundleLinks();
app.MapFactoryApi();
app.MapWebUi();

await app.InitializeFactoryAsync();
await app.RunAsync();
return 0;

/// <summary>Entry point; public so integration tests can host the app.</summary>
public partial class Program;
