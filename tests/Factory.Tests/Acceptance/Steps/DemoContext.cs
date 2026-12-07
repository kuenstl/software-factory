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

  private HttpResponseMessage? _response;

  /// <summary>
  /// The last HTTP response of the scenario, for steps such as "the response status is 404".
  /// Setting it disposes the one before.
  /// </summary>
  public HttpResponseMessage? Response
  {
    get => _response;
    set
    {
      if (!ReferenceEquals(_response, value))
      {
        _response?.Dispose();
      }

      _response = value;
    }
  }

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
