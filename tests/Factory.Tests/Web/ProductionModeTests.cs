using System.Net;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Factory.Tests.Support;
using Factory.Web.Hosting;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Factory.Tests.Web;

/// <summary>REQ-008 AC4, QUAL-005, QUAL-010: production mode starts only fully configured, signs in with Windows authentication and serves HTTPS only.</summary>
public sealed class ProductionModeTests : IDisposable
{
  private readonly TempDirectory _data = new();

  public void Dispose() => _data.Dispose();

  private WebApplicationFactory<Program> App(Dictionary<string, string?>? overrides = null, Action<IServiceCollection>? services = null)
  {
    var settings = new Dictionary<string, string?>
    {
      ["Factory:Mode"] = "Production",
      ["Factory:DataDirectory"] = _data.Path,
      ["Factory:SourceRepository"] = Path.Combine(_data.Path, "mirror"),
      ["Factory:Authentication:AllowedGroup"] = @"EXAMPLE\Factory Users",
      ["Factory:Secrets:Provider"] = "Vault",
      ["Factory:Executors:CopilotSdk:Enabled"] = "true",
      ["Factory:Jira:BaseUrl"] = "https://jira.example.test",
      ["Factory:Bitbucket:BaseUrl"] = "https://bitbucket.example.test",
      ["Factory:TeamCity:BaseUrl"] = "https://teamcity.example.test",
      ["Factory:SchedulerEnabled"] = "false",
    };
    foreach (var (key, value) in overrides ?? [])
    {
      settings[key] = value;
    }

    return new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
    {
      foreach (var (key, value) in settings)
      {
        b.UseSetting(key, value);
      }

      b.UseEnvironment("Production");
      if (services is not null)
      {
        b.ConfigureTestServices(services); // after Program.cs, so it replaces its registrations
      }
    });
  }

  /// <summary>
  /// The app on real Kestrel (Negotiate needs it), on an HTTPS and an HTTP port of the loopback,
  /// with a throwaway self-signed certificate.
  /// </summary>
  private (WebApplicationFactory<Program> App, Uri Https, Uri Http) Kestrel(Action<IServiceCollection>? services = null)
  {
    var app = App(services: services);
    using var key = RSA.Create(2048);
    var request = new CertificateRequest("CN=localhost", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
    var certificate = X509CertificateLoader.LoadPkcs12(request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1)).Export(X509ContentType.Pfx), null);
    app.UseKestrel(o =>
    {
      o.Listen(IPAddress.Loopback, 0, l => l.UseHttps(certificate));
      o.Listen(IPAddress.Loopback, 0);
    });
    app.StartServer();
    var addresses = app.Services.GetRequiredService<Microsoft.AspNetCore.Hosting.Server.IServer>()
      .Features.Get<Microsoft.AspNetCore.Hosting.Server.Features.IServerAddressesFeature>()!.Addresses.Select(a => new Uri(a)).ToList();
    return (app, addresses.Single(a => a.Scheme == "https"), addresses.Single(a => a.Scheme == "http"));
  }

  private static HttpClient Client(Uri baseAddress) => new(new HttpClientHandler
  {
    ServerCertificateCustomValidationCallback = (_, _, _, _) => true, // the throwaway test certificate
    AllowAutoRedirect = false,
  })
  { BaseAddress = baseAddress };

  [Fact]
  public async Task Startup_WhenFullyConfigured_ShouldAskForWindowsSignIn()
  {
    var (app, https, _) = Kestrel();
    using var _ = app;
    using var client = Client(https);

    var response = await client.GetAsync("/");

    Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    Assert.Contains("Negotiate", response.Headers.WwwAuthenticate.ToString());
  }

  [Fact]
  public async Task Request_WhenNotHttps_ShouldBeRefusedExceptTheProbe()
  {
    var (app, _, http) = Kestrel();
    using var _ = app;
    using var client = Client(http);

    Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/")).StatusCode);
    Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/healthz")).StatusCode);
  }

  [Fact]
  public async Task Startup_WhenJiraAndBitbucketAreUnreachable_ShouldStillStart()
  {
    var (app, https, _) = Kestrel();
    using var _ = app;
    using var client = Client(https);

    Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/healthz")).StatusCode);
  }

  [Theory]
  [InlineData("Factory:Authentication:AllowedGroup", "", "AllowedGroup")]
  [InlineData("Factory:Executors:CopilotSdk:Enabled", "false", "CopilotSdk:Enabled=true")]
  [InlineData("Factory:Secrets:Provider", "Environment", "development only")]
  [InlineData("Factory:Secrets:Provider", "ProtectedFile", "DpapiNgRule is required")]
  [InlineData("Factory:Jira:BaseUrl", "http://jira.example.test", "https://")]
  public void Startup_WhenASettingIsMissingOrUnsafe_ShouldRefuseAndSayWhich(string key, string value, string message)
  {
    using var app = App(new() { [key] = value });

    var error = Assert.Throws<InvalidOperationException>(() => app.Services);

    Assert.Contains(message, error.Message);
  }

  [Theory]
  [InlineData(@"EXAMPLE\Factory Users", true)]
  [InlineData("S-1-5-21-1-2-3-1234", true)]
  [InlineData(@"EXAMPLE\Others", false)]
  public void IsMember_WhenTheUserHasGroupClaims_ShouldMatchByNameOrSid(string group, bool expected)
  {
    var identity = new ClaimsIdentity(
      [new Claim(ClaimTypes.Role, @"EXAMPLE\Factory Users"), new Claim(ClaimTypes.GroupSid, "S-1-5-21-1-2-3-1234")],
      "Negotiate", ClaimTypes.Name, ClaimTypes.Role);

    Assert.Equal(expected, ProductionHosting.IsMember(new ClaimsPrincipal(identity), group));
  }

  /// <summary>A first clone that never ends.</summary>
  private sealed class HangingMirror : Factory.Core.Ports.ISourceMirror
  {
    public async Task<Factory.Core.Ports.SourceSnapshot> RefreshAsync(string branch, CancellationToken ct = default)
    {
      await Task.Delay(Timeout.Infinite, ct);
      throw new InvalidOperationException();
    }

    public Task<Factory.Core.Ports.SourceSnapshot?> PeekAsync(CancellationToken ct = default) => Task.FromResult<Factory.Core.Ports.SourceSnapshot?>(null);
  }

  [Fact]
  public async Task Startup_WhenTheFirstCloneTakesLong_ShouldServeRequestsMeanwhile()
  {
    var (app, https, _) = Kestrel(s => s.AddSingleton<Factory.Core.Ports.ISourceMirror>(new HangingMirror()));
    using var _ = app;
    using var client = Client(https);

    Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/healthz")).StatusCode);
  }
}
