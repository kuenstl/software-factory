using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Factory.Tests.Support;
using Factory.Web.Api;
using Factory.Web.Hosting.Desktop;
using Microsoft.Extensions.DependencyInjection;

namespace Factory.Tests.Web;

/// <summary>REQ-017 AC3, AC4, AC8: the desktop app's backend (ADR-0020, ADR-0030).</summary>
public sealed class DesktopHostingTests : IDisposable
{
  private readonly TempDirectory _state = new();

  public void Dispose() => _state.Dispose();

  private DemoApp Desktop() => new() { DesktopStateDirectory = _state.Path };

  private static HttpClient Client(DemoApp app, string? token)
  {
    var client = app.CreateClient();
    if (token is not null)
    {
      client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
    }

    return client;
  }

  [Fact]
  public async Task Api_WhenCalledWithoutTheToken_ShouldRefuse()
  {
    using var app = Desktop();

    var response = await Client(app, null).GetAsync("/api/me");

    Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
  }

  [Fact]
  public async Task Api_WhenCalledWithAnotherToken_ShouldRefuse()
  {
    using var app = Desktop();

    var response = await Client(app, DesktopSession.Start().Token).GetAsync("/api/me");

    Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
  }

  [Fact]
  public async Task Api_WhenCalledWithTheToken_ShouldSignInTheUserTheBackendRunsAs()
  {
    using var app = Desktop();
    var token = app.Services.GetRequiredService<DesktopSession>().Token;

    var me = await Client(app, token).GetFromJsonAsync<MeDto>("/api/me");

    Assert.Equal(Environment.UserName, me!.User);
  }

  [Fact]
  public async Task Api_WhenTheTokenComesFromAnotherMachine_ShouldRefuse()
  {
    using var app = Desktop();
    var token = app.Services.GetRequiredService<DesktopSession>().Token;

    var context = await app.Server.SendAsync(c =>
    {
      c.Request.Method = "GET";
      c.Request.Path = "/api/me";
      c.Request.Headers.Authorization = "Bearer " + token;
      c.Connection.RemoteIpAddress = IPAddress.Parse("10.1.2.3");
    });

    Assert.Equal(401, context.Response.StatusCode);
  }

  [Theory]
  [InlineData("localhost", HttpStatusCode.OK)]
  [InlineData("127.0.0.1:5123", HttpStatusCode.OK)]
  [InlineData("attacker.example", HttpStatusCode.BadRequest)]
  [InlineData("factory.attacker.example:5123", HttpStatusCode.BadRequest)]
  public async Task Request_WhenTheHostHeaderIsGiven_ShouldBeServedOnlyForLoopbackNames(string host, HttpStatusCode expected)
  {
    using var app = Desktop();
    var request = new HttpRequestMessage(HttpMethod.Get, "/healthz");
    request.Headers.Host = host;

    var response = await app.CreateClient().SendAsync(request);

    Assert.Equal(expected, response.StatusCode);
  }

  [Fact]
  public void Startup_WhenAnotherBackendOfTheUserRuns_ShouldStop()
  {
    using var first = Desktop();
    _ = first.Services;
    using var second = Desktop();

    var error = Record.Exception(() => second.Services);

    Assert.IsType<BackendAlreadyRunningException>(error);
  }

  [Fact]
  public void Startup_WhenTheFormerBackendStopped_ShouldStart()
  {
    using (var first = Desktop())
    {
      _ = first.Services;
    }

    using var second = Desktop();

    Assert.NotNull(second.Services.GetRequiredService<DesktopSession>());
  }

  [Fact]
  public async Task BackendFile_WhenTheBackendListens_ShouldNameItsAddressAndTokenForThisUserOnly()
  {
    using var app = Desktop();
    app.UseKestrel(0);
    app.StartServer();
    var path = Path.Combine(_state.Path, BackendFile.FileName);

    var info = BackendFile.Read(path);
    using var client = new HttpClient { BaseAddress = new Uri(info.Url) };
    client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", info.Token);
    var me = await client.GetFromJsonAsync<MeDto>("/api/me");

    Assert.StartsWith("http://127.0.0.1:", info.Url);
    Assert.Equal(Environment.ProcessId, info.ProcessId);
    Assert.Equal(Environment.UserName, me!.User);
    if (!OperatingSystem.IsWindows())
    {
      Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(path));
      Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute, File.GetUnixFileMode(_state.Path));
    }
  }

  [Fact]
  public void BackendFile_WhenTheBackendStops_ShouldBeDeleted()
  {
    var path = Path.Combine(_state.Path, BackendFile.FileName);
    using (var app = Desktop())
    {
      app.UseKestrel(0);
      app.StartServer();
      Assert.True(File.Exists(path));
    }

    Assert.False(File.Exists(path));
  }

  [Fact]
  public void BackendFile_WhenWrittenAgain_ShouldReplaceTheFormerOne()
  {
    var path = Path.Combine(_state.Path, BackendFile.FileName);
    BackendFile.Write(path, new BackendInfo("http://127.0.0.1:1", "old", 1));

    BackendFile.Write(path, new BackendInfo("http://127.0.0.1:2", "new", 2));

    Assert.Equal(new BackendInfo("http://127.0.0.1:2", "new", 2), BackendFile.Read(path));
  }

  [Fact]
  public void Accepts_WhenGivenATokenOfAnotherLength_ShouldRefuse()
  {
    var session = new DesktopSession("abc");

    Assert.True(session.Accepts("abc"));
    Assert.False(session.Accepts("abcd"));
    Assert.False(session.Accepts(""));
  }

  [Fact]
  public void Start_WhenCalledTwice_ShouldMakeDifferentLongTokens()
  {
    var (a, b) = (DesktopSession.Start().Token, DesktopSession.Start().Token);

    Assert.NotEqual(a, b);
    Assert.Equal(64, a.Length);
  }

  [Fact]
  public void Resolve_WhenConfigured_ShouldUseThatFolder() =>
    Assert.Equal(_state.Path, StateDirectory.Resolve(_state.Path));

  [Fact]
  public void Resolve_WhenNotConfigured_ShouldUseTheUsersStateFolder()
  {
    var folder = StateDirectory.Resolve("");

    Assert.True(Path.IsPathRooted(folder));
    Assert.Contains(OperatingSystem.IsLinux() ? "software-factory" : "SoftwareFactory", folder);
  }
}
