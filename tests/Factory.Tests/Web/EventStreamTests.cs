using System.Net;
using System.Net.Http.Headers;
using System.Net.ServerSentEvents;
using Factory.Tests.Support;
using Factory.Web.Hosting;
using Factory.Web.Hosting.Desktop;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Factory.Tests.Web;

/// <summary>REQ-030 AC1, AC4, AC5: the event stream under <c>/api/events</c>.</summary>
public sealed class EventStreamTests : IDisposable
{
  private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);
  private readonly TempDirectory _state = new();

  public void Dispose() => _state.Dispose();

  [Fact]
  public async Task Events_WhenTheBackendStops_ShouldEndTheStream()
  {
    using var app = new DemoApp();
    var feed = app.Services.GetRequiredService<ChangeFeed>();
    using var response = await OpenAsync(app.CreateClient());
    var events = SseParser.Create(await response.Content.ReadAsStreamAsync()).EnumerateAsync().GetAsyncEnumerator();
    Assert.True(await events.MoveNextAsync().AsTask().WaitAsync(Patience));

    app.Services.GetRequiredService<IHostApplicationLifetime>().StopApplication();

    Assert.False(await events.MoveNextAsync().AsTask().WaitAsync(Patience));
    Assert.Equal(0, feed.SubscriberCount);
  }

  [Fact]
  public async Task Events_WhenNothingChanges_ShouldSendKeepAlives()
  {
    using var app = new DemoApp { ExtraServices = s => s.AddSingleton(new ChangeFeed { KeepAlive = TimeSpan.FromMilliseconds(50) }) };
    using var response = await OpenAsync(app.CreateClient());
    var events = SseParser.Create(await response.Content.ReadAsStreamAsync()).EnumerateAsync().GetAsyncEnumerator();

    var types = new List<string>();
    while (types.Count < 3)
    {
      Assert.True(await events.MoveNextAsync().AsTask().WaitAsync(Patience));
      types.Add(events.Current.EventType);
    }

    Assert.Equal(["ready", "ping", "ping"], types);
  }

  [Fact]
  public async Task Events_WhenTheDesktopBackendIsCalledWithItsToken_ShouldOpen()
  {
    using var app = new DemoApp { DesktopStateDirectory = _state.Path };
    var client = app.CreateClient();
    client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", app.Services.GetRequiredService<DesktopSession>().Token);

    using var response = await OpenAsync(client);

    Assert.Equal(HttpStatusCode.OK, response.StatusCode);
  }

  [Fact]
  public async Task Events_WhenTheDesktopBackendIsCalledWithoutItsToken_ShouldRefuse()
  {
    using var app = new DemoApp { DesktopStateDirectory = _state.Path };

    using var response = await app.CreateClient().GetAsync("/api/events");

    Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
  }

  private static async Task<HttpResponseMessage> OpenAsync(HttpClient client)
  {
    var request = new HttpRequestMessage(HttpMethod.Get, "/api/events");
    return await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
  }
}
