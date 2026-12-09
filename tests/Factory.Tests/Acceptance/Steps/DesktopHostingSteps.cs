using System.Net.Http.Headers;
using System.Net.Http.Json;
using Factory.Tests.Support;
using Factory.Web.Api;
using Factory.Web.Hosting.Desktop;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Reqnroll;

namespace Factory.Tests.Acceptance.Steps;

/// <summary>Step bindings of DesktopHosting.feature (REQ-017 AC3, AC4, AC8; ADR-0030).</summary>
[Binding]
public sealed class DesktopHostingSteps(DemoContext demo) : IDisposable
{
  private readonly TempDirectory _state = new();
  private Exception? _secondStart;
  private IHostApplicationLifetime? _lifetime;

  [Given("the factory runs as a desktop backend")]
  public void GivenADesktopBackend() => demo.App = new DemoApp { DesktopStateDirectory = _state.Path };

  [Given("the factory runs as a desktop backend on a free port")]
  public void GivenADesktopBackendOnAFreePort()
  {
    GivenADesktopBackend();
    demo.App!.UseKestrel(0);
    demo.App.StartServer();
  }

  [When(@"^the client reads /api/me without the token$")]
  public async Task WhenReadingWithoutTheToken() => demo.Response = await demo.RequireApp().CreateClient().GetAsync("/api/me");

  [When(@"^the client reads /api/me with the token of this start$")]
  public async Task WhenReadingWithTheToken() => demo.Response = await WithToken().GetAsync("/api/me");

  [Then("the client is signed in as the user the backend runs as")]
  public async Task ThenSignedInAsTheBackendsUser() =>
    Assert.Equal(Environment.UserName, (await demo.Response!.Content.ReadFromJsonAsync<MeDto>())!.User);

  [When("a web page served from {string} calls the backend with the token")]
  public async Task WhenAPageFromAnotherHostCalls(string host)
  {
    // DNS rebinding: the attacker's name resolves to 127.0.0.1, so only the Host header tells.
    var request = new HttpRequestMessage(HttpMethod.Get, "/api/me");
    request.Headers.Host = host;
    demo.Response = await WithToken().SendAsync(request);
  }

  [Then("backend.json names a loopback address and the token of this start")]
  public void ThenTheBackendFileNamesAddressAndToken()
  {
    var info = BackendFile.Read(BackendFilePath);
    Assert.StartsWith("http://127.0.0.1:", info.Url);
    Assert.Equal(demo.RequireApp().Services.GetRequiredService<DesktopSession>().Token, info.Token);
  }

  [Then("only the user can read backend.json")]
  public void ThenOnlyTheUserCanRead()
  {
    // On Windows the ACL of %LOCALAPPDATA% admits only the user (ADR-0030); this checks the Unix modes.
    if (!OperatingSystem.IsWindows())
    {
      Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(BackendFilePath));
      Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute, File.GetUnixFileMode(_state.Path));
    }
  }

  [When("a second desktop backend starts for the same user")]
  public void WhenASecondBackendStarts()
  {
    _ = demo.RequireApp().Services;
    using var second = new DemoApp { DesktopStateDirectory = _state.Path };
    _secondStart = Record.Exception(() => second.Services);
  }

  [Then("the second backend stops because one runs already")]
  public void ThenTheSecondBackendStops() => Assert.IsType<BackendAlreadyRunningException>(_secondStart);

  [When("the app stops the backend with the token of this start")]
  public async Task WhenTheAppStopsTheBackend()
  {
    // Taken first: once stopped, the backend disposes its services.
    _lifetime = demo.RequireApp().Services.GetRequiredService<IHostApplicationLifetime>();
    demo.Response = await StopAsync(WithToken());
  }

  [When("the client stops the backend")]
  public async Task WhenTheClientStopsTheBackend() => demo.Response = await StopAsync(demo.RequireApp().CreateClient());

  [Then("the backend shuts down")]
  public async Task ThenTheBackendShutsDown()
  {
    // The backend stops once the 202 is sent, which can be just after the client has read it:
    // wait for the stop signal itself, at most 10 seconds, rather than checking it at once.
    var stopping = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    using (_lifetime!.ApplicationStopping.Register(() => stopping.TrySetResult()))
    {
      await stopping.Task.WaitAsync(TimeSpan.FromSeconds(10));
    }
  }

  private static Task<HttpResponseMessage> StopAsync(HttpClient client)
  {
    var request = new HttpRequestMessage(HttpMethod.Post, "/api/backend/stop");
    request.Headers.Add(FactoryApi.RequestHeader, "1");
    return client.SendAsync(request);
  }

  private string BackendFilePath => Path.Combine(_state.Path, BackendFile.FileName);

  private HttpClient WithToken()
  {
    var app = demo.RequireApp();
    var client = app.CreateClient();
    client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", app.Services.GetRequiredService<DesktopSession>().Token);
    return client;
  }

  public void Dispose() => _state.Dispose();
}
