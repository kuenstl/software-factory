using Factory.Core.Review;
using Factory.Core.Verification;
using Factory.Executors.Fake;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Negotiate;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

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

  /// <summary>
  /// Server hosting (REQ-018) for this AD group, with <see cref="TestWindowsSignIn"/> in place of
  /// Negotiate. Null means laptop hosting.
  /// </summary>
  public string? ServerGroup { get; init; }

  /// <summary>Server settings left out on purpose, e.g. <c>Factory:Server:AllowedGroup</c>.</summary>
  public HashSet<string> MissingServerSettings { get; } = [];

  /// <summary>The Windows user every client of a server is signed in as, and their groups; null is anonymous.</summary>
  public (string User, string[] Groups)? WindowsUser { get; set; }

  /// <summary><c>Factory:Secrets</c>, e.g. <c>Protected</c> (QUAL-005).</summary>
  public string? Secrets { get; init; }

  /// <summary>Registers the CopilotSdkExecutor (it is never started in tests).</summary>
  public bool CopilotSdkEnabled { get; init; }

  /// <summary>Every request a reviewer session got, to check what the reviewer saw (REQ-007 AC10).</summary>
  public System.Collections.Concurrent.ConcurrentQueue<HunkReviewRequest> ReviewerRequests { get; } = new();

  /// <summary>
  /// Runs the check against today's code for real, on the demo repository's Reqnroll tests. Otherwise every hidden
  /// scenario fails at once (<see cref="FailingScenarioBaseline"/>).
  /// </summary>
  public bool RealScenarioCheck { get; init; }

  /// <summary>
  /// What mutation-tests a run in this app (REQ-bgg8 AC9): nothing by default, so no test needs Stryker or the network.
  /// </summary>
  public IMutationTester MutationTester { get; init; } = new NoMutationTesting();

  /// <summary>
  /// <c>Factory:Scenarios:Hidden</c> (REQ-038 AC10, ADR-xj9m). Off by default in the factory, but on in tests by default,
  /// as most of them exercise the hidden scenarios; <c>null</c> leaves the setting out, so the factory's default applies.
  /// <see cref="Settings"/> wins over it.
  /// </summary>
  public bool? HiddenScenarios { get; init; } = true;

  /// <summary>Last changes to the services, e.g. a connector that fails on purpose.</summary>
  public Action<IServiceCollection>? ExtraServices { get; init; }

  /// <summary>More settings, e.g. those real mode saved and demo mode must not use (REQ-001 AC2).</summary>
  public Dictionary<string, string> Settings { get; init; } = [];

  /// <summary>The clock every service sees; the night scenarios move it.</summary>
  public FixedTimeProvider Time { get; } = new();

  protected override void ConfigureWebHost(IWebHostBuilder builder)
  {
    builder.ConfigureTestServices(services =>
    {
      services.AddSingleton<TimeProvider>(Time);
      services.AddSingleton<IHunkReviewer>(new RecordingHunkReviewer(new DemoHunkReviewer(), ReviewerRequests));
      services.AddSingleton(MutationTester);
      if (!RealScenarioCheck)
      {
        services.AddSingleton<IScenarioBaseline, FailingScenarioBaseline>();
      }
      if (ServerGroup is not null)
      {
        services.AddAuthentication(TestWindowsSignIn.SchemeName)
          .AddScheme<AuthenticationSchemeOptions, TestWindowsSignIn>(TestWindowsSignIn.SchemeName, null);
      }

      ExtraServices?.Invoke(services);
    });
    // Tests tick the night runner by hand.
    builder.UseSetting("Factory:SchedulerEnabled", "false");
    // Tests sync the tickets by hand (TicketSyncLoop.TickAsync).
    builder.UseSetting("Factory:TicketSyncInterval", "00:00:00");
    // The FakeExecutor answers at once (REQ-006 AC11 paces it only in the demo).
    builder.UseSetting("Factory:DemoRunStepDelay", "00:00:00");
    // UseSetting, not ConfigureAppConfiguration: Program.cs reads these before Build().
    builder.UseSetting("Factory:Mode", "Demo");
    builder.UseSetting("Factory:DataDirectory", _data.Path);
    if (HiddenScenarios is { } hidden)
    {
      builder.UseSetting("Factory:Scenarios:Hidden", hidden ? "true" : "false");
    }
    foreach (var (key, value) in Settings)
    {
      builder.UseSetting(key, value);
    }
    if (DesktopStateDirectory is not null)
    {
      builder.UseSetting("Factory:Hosting", "Desktop");
      builder.UseSetting("Factory:StateDirectory", DesktopStateDirectory);
    }

    if (ServerGroup is not null)
    {
      var server = new Dictionary<string, string>
      {
        ["Factory:Hosting"] = "Server",
        ["Factory:Secrets"] = "Protected",
        ["Factory:Server:AllowedGroup"] = ServerGroup,
        // TestServer never starts Kestrel, so the certificate is never looked up.
        ["Factory:Server:CertificateThumbprint"] = "0000000000000000000000000000000000000000",
        ["Factory:Server:KeyProtectionDescriptor"] = "SID=S-1-5-32-544",
      };
      foreach (var (key, value) in server.Where(s => !MissingServerSettings.Contains(s.Key)))
      {
        builder.UseSetting(key, value);
      }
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

  protected override IHost CreateHost(IHostBuilder builder)
  {
    var host = base.CreateHost(builder);
    if (ServerGroup is not null)
    {
      // Negotiate answers every request itself and needs Kestrel's connection items, which
      // TestServer has not; TestWindowsSignIn signs people in instead.
      host.Services.GetRequiredService<IAuthenticationSchemeProvider>().RemoveScheme(NegotiateDefaults.AuthenticationScheme);
    }

    return host;
  }

  protected override void ConfigureClient(HttpClient client)
  {
    base.ConfigureClient(client);
    if (WindowsUser is var (user, groups))
    {
      client.DefaultRequestHeaders.Add(TestWindowsSignIn.UserHeader, user);
      client.DefaultRequestHeaders.Add(TestWindowsSignIn.GroupsHeader, string.Join(',', groups));
    }
  }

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
