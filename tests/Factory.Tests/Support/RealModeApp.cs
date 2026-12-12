using Factory.Web.Hosting.Desktop;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Factory.Tests.Support;

/// <summary>
/// The orchestrator in real mode (REQ-031) as a desktop backend, with its own data and state
/// folders. The connectors point at <c>*.example.test</c> and no token is stored, so no request
/// leaves the machine: the bearer handler stops each one before it is sent.
/// </summary>
public sealed class RealModeApp : WebApplicationFactory<Program>
{
  private readonly TempDirectory _data = new();
  private readonly TempDirectory _state = new();

  /// <summary>The data folder: its protected store holds the tokens (QUAL-005).</summary>
  public string DataDirectory => _data.Path;

  /// <summary>Settings that replace the defaults below, e.g. <c>Factory:Hosting=Laptop</c>.</summary>
  public Dictionary<string, string> Settings { get; } = [];

  /// <summary>Last changes to the services, e.g. a Jira that never answers.</summary>
  public Action<IServiceCollection>? ExtraServices { get; set; }

  protected override void ConfigureWebHost(IWebHostBuilder builder)
  {
    var settings = new Dictionary<string, string>
    {
      ["Factory:Mode"] = "Production",
      ["Factory:Hosting"] = "Desktop",
      ["Factory:StateDirectory"] = _state.Path,
      ["Factory:DataDirectory"] = _data.Path,
      ["Factory:Secrets"] = "Protected",
      ["Factory:SchedulerEnabled"] = "false",
      ["Factory:TicketSyncInterval"] = "00:00:00",
      ["Factory:Executors:CopilotSdk:Enabled"] = "true",
      ["Factory:Jira:BaseUrl"] = "https://jira.example.test",
      ["Factory:Bitbucket:BaseUrl"] = "https://bitbucket.example.test",
      ["Factory:TeamCity:BaseUrl"] = "https://teamcity.example.test",
    };
    foreach (var (key, value) in Settings)
    {
      settings[key] = value;
    }

    // UseSetting, not ConfigureAppConfiguration: Program.cs reads these before Build().
    foreach (var (key, value) in settings)
    {
      builder.UseSetting(key, value);
    }

    builder.ConfigureTestServices(services => ExtraServices?.Invoke(services));
    builder.UseEnvironment("Development");
  }

  /// <summary>A client with the desktop token of this start.</summary>
  public HttpClient CreateSignedInClient()
  {
    var client = CreateClient();
    client.DefaultRequestHeaders.Authorization = new("Bearer", Services.GetRequiredService<DesktopSession>().Token);
    return client;
  }

  protected override void Dispose(bool disposing)
  {
    base.Dispose(disposing);
    if (disposing)
    {
      _data.Dispose();
      _state.Dispose();
    }
  }
}
