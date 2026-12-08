using Factory.Core;
using Factory.Web.Api;
using Factory.Web.Hosting;
using Factory.Web.Hosting.Desktop;
using Microsoft.AspNetCore.Authorization;

// First, before any secret is read: agent code runs as this account (ADR-0018).
var hardened = ProcessHardening.Apply();

var builder = WebApplication.CreateBuilder(args);

// `Factory.Web secrets set <name>` stores a token instead of starting the backend (QUAL-005).
if (args is [SecretsCommand.Name, .. var command])
{
  return await SecretsCommand.RunAsync(
    SecretsCommand.Words(command), SecretsCommand.DataDirectory(builder.Configuration, builder.Environment.ContentRootPath), Console.In, Console.Out, Console.Error);
}

var factory = builder.Configuration.GetSection(FactoryOptions.Section).Get<FactoryOptions>() ?? new FactoryOptions();

var mode = factory.Mode;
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

// How the backend is reached and who is signed in (ADR-0030); orthogonal to the mode.
switch (factory.Hosting)
{
  case FactoryHosting.Laptop:
    builder.Services.AddDemoSignIn();
    break;
  case FactoryHosting.Desktop:
    builder.AddDesktopHosting(factory.StateDirectory);
    break;
  default:
    throw new InvalidOperationException(
      $"Factory:Hosting={factory.Hosting} is not available yet: it needs Windows authentication (REQ-018). Use Laptop or Desktop.");
}

// Every endpoint needs a signed-in user unless it says otherwise; the UI's files do not (WebUi).
builder.Services.AddAuthorizationBuilder()
  .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());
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
