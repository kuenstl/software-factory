using System.Net;
using System.Net.ServerSentEvents;
using System.Threading.Channels;
using Reqnroll;

namespace Factory.Tests.Acceptance.Steps;

/// <summary>Step bindings of LiveUpdates.feature (REQ-030): the event stream as a client reads it.</summary>
[Binding]
public sealed class LiveUpdatesSteps(DemoContext demo) : IDisposable
{
  private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

  private readonly CancellationTokenSource _stop = new();
  private readonly Channel<SseItem<string>> _events = Channel.CreateUnbounded<SseItem<string>>();
  private HttpResponseMessage? _stream;

  [Given("the client follows {word}")]
  [When("the client follows {word}")]
  public async Task WhenTheClientFollows(string path)
  {
    var request = new HttpRequestMessage(HttpMethod.Get, path);
    request.Headers.Accept.ParseAdd("text/event-stream");
    _stream = await demo.RequireApp().CreateClient().SendAsync(request, HttpCompletionOption.ResponseHeadersRead, _stop.Token);
    Assert.Equal(HttpStatusCode.OK, _stream.StatusCode);
    Assert.Equal("text/event-stream", _stream.Content.Headers.ContentType?.MediaType);
    var body = await _stream.Content.ReadAsStreamAsync(_stop.Token);
    _ = Task.Run(async () =>
    {
      try
      {
        await foreach (var item in SseParser.Create(body).EnumerateAsync(_stop.Token))
        {
          await _events.Writer.WriteAsync(item, _stop.Token);
        }
      }
      catch (Exception e) when (e is OperationCanceledException or IOException)
      {
        // The scenario ended or the app stopped.
      }
      finally
      {
        _events.Writer.TryComplete();
      }
    });

    // Every stream opens with "ready"; the later steps read what follows it.
    Assert.Equal("ready", (await NextAsync()).EventType);
  }

  [Then("the event stream sends {string}")]
  public void ThenTheEventStreamSends(string eventType) =>
    // The follow step has read it already; reaching here means it came first.
    Assert.Equal("ready", eventType);

  [Then("the event stream announces {string} and {string}")]
  public async Task ThenTheEventStreamAnnounces(string first, string second)
  {
    var missing = new HashSet<string> { first, second };
    while (missing.Count > 0)
    {
      var item = await NextAsync();
      if (item.EventType == "ping")
      {
        continue;
      }

      Assert.Equal("changed", item.EventType);
      missing.Remove(item.Data);
    }
  }

  private async Task<SseItem<string>> NextAsync()
  {
    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
    timeout.CancelAfter(Patience);
    return await _events.Reader.ReadAsync(timeout.Token);
  }

  public void Dispose()
  {
    _stop.Cancel();
    _stream?.Dispose();
    _stop.Dispose();
  }
}
