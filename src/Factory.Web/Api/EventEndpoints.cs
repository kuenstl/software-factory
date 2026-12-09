using System.Net.ServerSentEvents;
using System.Runtime.CompilerServices;
using Factory.Web.Hosting;

namespace Factory.Web.Api;

/// <summary>Live updates (REQ-030, ADR-0032): a stream of Server-Sent Events naming the areas that changed.</summary>
internal static class EventEndpoints
{
  /// <summary>The first event of every stream: the client is connected and reads what it missed.</summary>
  public const string Ready = "ready";

  /// <summary>An area changed; its data is the area's name.</summary>
  public const string Changed = "changed";

  /// <summary>Nothing changed for <see cref="ChangeFeed.KeepAlive"/>; the stream is still open.</summary>
  public const string Ping = "ping";

  public static void MapEventEndpoints(this RouteGroupBuilder api) =>
    api.MapGet("/events", (ChangeFeed feed, IHostApplicationLifetime lifetime, CancellationToken ct) =>
      TypedResults.ServerSentEvents(StreamAsync(feed, lifetime.ApplicationStopping, ct)));

  // Ends when the client goes away or the backend stops, so a stream never holds up a shutdown (REQ-030 AC4).
  private static async IAsyncEnumerable<SseItem<string>> StreamAsync(
    ChangeFeed feed, CancellationToken stopping, [EnumeratorCancellation] CancellationToken ct)
  {
    using var both = CancellationTokenSource.CreateLinkedTokenSource(stopping, ct);
    // Subscribed before the ready event, so nothing saved after it is missed.
    using var subscription = feed.Subscribe();
    yield return new SseItem<string>("", Ready);
    await foreach (var areas in subscription.ReadAllAsync(feed.KeepAlive, both.Token))
    {
      if (areas.Count == 0)
      {
        yield return new SseItem<string>("", Ping);
      }

      foreach (var area in areas)
      {
        yield return new SseItem<string>(area, Changed);
      }
    }
  }
}
