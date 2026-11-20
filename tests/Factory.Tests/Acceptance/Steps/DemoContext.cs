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

  public DemoApp RequireApp() => App ?? throw new InvalidOperationException("Start with \"Given the factory runs in demo mode\"");

  public void Dispose()
  {
    App?.Dispose();
    Config?.Dispose();
  }
}
