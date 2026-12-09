using Factory.Core.Review;
using Factory.Executors.Fake;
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

  /// <summary>A built web UI (REQ-020) other than <c>wwwroot/ui</c>.</summary>
  public string? UiDirectory { get; init; }

  /// <summary>
  /// Desktop hosting (REQ-017) with its state folder here, e.g. shared by two apps to test the lock.
  /// Null means laptop hosting.
  /// </summary>
  public string? DesktopStateDirectory { get; init; }

  /// <summary><c>Factory:Secrets</c>, e.g. <c>Protected</c> (QUAL-005).</summary>
  public string? Secrets { get; init; }

  /// <summary>Registers the CopilotSdkExecutor (it is never started in tests).</summary>
  public bool CopilotSdkEnabled { get; init; }

  /// <summary>Every request a reviewer session got, to check what the reviewer saw (REQ-007 AC10).</summary>
  public System.Collections.Concurrent.ConcurrentQueue<HunkReviewRequest> ReviewerRequests { get; } = new();

  /// <summary>Last changes to the services, e.g. a connector that fails on purpose.</summary>
  public Action<IServiceCollection>? ExtraServices { get; init; }

  /// <summary>The clock every service sees; the night scenarios move it.</summary>
  public FixedTimeProvider Time { get; } = new();

  protected override void ConfigureWebHost(IWebHostBuilder builder)
  {
    builder.ConfigureTestServices(services =>
    {
      services.AddSingleton<TimeProvider>(Time);
      services.AddSingleton<IHunkReviewer>(new RecordingHunkReviewer(new DemoHunkReviewer(), ReviewerRequests));
      ExtraServices?.Invoke(services);
    });
    // Tests tick the night runner by hand.
    builder.UseSetting("Factory:SchedulerEnabled", "false");
    // UseSetting, not ConfigureAppConfiguration: Program.cs reads these before Build().
    builder.UseSetting("Factory:Mode", "Demo");
    builder.UseSetting("Factory:DataDirectory", _data.Path);
    if (DesktopStateDirectory is not null)
    {
      builder.UseSetting("Factory:Hosting", "Desktop");
      builder.UseSetting("Factory:StateDirectory", DesktopStateDirectory);
    }

    if (Secrets is not null)
    {
      builder.UseSetting("Factory:Secrets", Secrets);
    }

    if (CopilotSdkEnabled)
    {
      builder.UseSetting("Factory:Executors:CopilotSdk:Enabled", "true");
    }

    if (UiDirectory is not null)
    {
      builder.UseSetting("Factory:UiDirectory", UiDirectory);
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

/// <summary>Passes every request on and keeps a copy.</summary>
public sealed class RecordingHunkReviewer(IHunkReviewer inner, System.Collections.Concurrent.ConcurrentQueue<HunkReviewRequest> requests) : IHunkReviewer
{
  public Task<HunkReview> ReviewAsync(HunkReviewRequest request, CancellationToken ct = default)
  {
    requests.Enqueue(request);
    return inner.ReviewAsync(request, ct);
  }
}
