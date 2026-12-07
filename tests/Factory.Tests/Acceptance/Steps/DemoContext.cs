using Factory.Tests.Support;

namespace Factory.Tests.Acceptance.Steps;

/// <summary>
/// The demo app of one scenario, shared by every step class through Reqnroll's
/// constructor injection. Reqnroll creates one per scenario and disposes it afterwards.
/// </summary>
public sealed class DemoContext : IDisposable
{
  public DemoApp? App { get; set; }

  public FactoryConfigCopy? Config { get; set; }

  /// <summary>The last HTTP response of the scenario, for steps such as "the response status is 404".</summary>
  public HttpResponseMessage? Response { get; set; }

  /// <summary>A built web UI of the scenario (REQ-020).</summary>
  public TempDirectory? Ui { get; set; }

  public DemoApp RequireApp() => App ?? throw new InvalidOperationException("Start with \"Given the factory runs in demo mode\"");

  public void Dispose()
  {
    App?.Dispose();
    Config?.Dispose();
    Response?.Dispose();
    Ui?.Dispose();
  }
}
