using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Factory.Tests.Support;

/// <summary>The orchestrator in demo mode, with its own data folder per instance.</summary>
public sealed class DemoApp : WebApplicationFactory<Program>
{
  private readonly TempDirectory _data = new();

  /// <summary>A factory/ folder other than this repository's, e.g. a broken copy.</summary>
  public string? ConfigDirectory { get; init; }

  /// <summary>Registers the CopilotSdkExecutor (it is never started in tests).</summary>
  public bool CopilotSdkEnabled { get; init; }

  /// <summary>The clock every service sees; the night scenarios move it.</summary>
  public FixedTimeProvider Time { get; } = new();

  protected override void ConfigureWebHost(IWebHostBuilder builder)
  {
    builder.ConfigureTestServices(services => services.AddSingleton<TimeProvider>(Time));
    // Tests tick the night runner by hand.
    builder.UseSetting("Factory:SchedulerEnabled", "false");
    // UseSetting, not ConfigureAppConfiguration: Program.cs reads these before Build().
    builder.UseSetting("Factory:Mode", "Demo");
    builder.UseSetting("Factory:DataDirectory", _data.Path);
    if (CopilotSdkEnabled)
    {
      builder.UseSetting("Factory:Executors:CopilotSdk:Enabled", "true");
    }

    if (ConfigDirectory is not null)
    {
      builder.UseSetting("Factory:ConfigDirectory", ConfigDirectory);
    }

    builder.UseEnvironment("Development");
  }

  public string DataDirectory => _data.Path;

  protected override void Dispose(bool disposing)
  {
    base.Dispose(disposing);
    if (disposing)
    {
      _data.Dispose();
    }
  }
}
