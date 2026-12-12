using System.Runtime.CompilerServices;
using System.Threading.Channels;

namespace Factory.Web.Hosting;

/// <summary>
/// Tells every open page which areas of the factory changed (REQ-030, ADR-0032). It carries only
/// area names such as <c>runs</c>, never data: a page reads the data again through the API.
/// </summary>
public sealed class ChangeFeed
{
  /// <summary>The areas, as the UI's load functions depend on them (<c>factory:&lt;area&gt;</c>).</summary>
  public static readonly IReadOnlyList<string> Areas = ["tickets", "refinements", "plans", "runs", "reviews", "audit", RunProgress.Area];

  private readonly Lock _gate = new();
  private readonly List<Subscription> _subscribers = [];

  /// <summary>
  /// How long a stream may stay silent before it sends a keep-alive, so proxies keep it open and
  /// the UI can tell a quiet stream from a dead one (REQ-030 AC4, AC5). Tests shorten it.
  /// </summary>
  public TimeSpan KeepAlive { get; init; } = TimeSpan.FromSeconds(15);

  /// <summary>Announces areas to every subscriber; an area a subscriber has not read yet is not queued twice (REQ-030 AC3).</summary>
  public void Publish(IEnumerable<string> areas)
  {
    var changed = areas.Distinct().ToList();
    if (changed.Count == 0)
    {
      return;
    }

    lock (_gate)
    {
      foreach (var subscriber in _subscribers)
      {
        subscriber.Add(changed);
      }
    }
  }

  /// <summary>The number of open subscriptions, for tests.</summary>
  public int SubscriberCount
  {
    get
    {
      lock (_gate)
      {
        return _subscribers.Count;
      }
    }
  }

  /// <summary>
  /// Starts collecting the areas that change from now on; dispose it to stop. Subscribing before
  /// reading means nothing saved in between is missed.
  /// </summary>
  public Subscription Subscribe()
  {
    var subscription = new Subscription(this);
    lock (_gate)
    {
      _subscribers.Add(subscription);
    }

    return subscription;
  }

  private void Unsubscribe(Subscription subscription)
  {
    lock (_gate)
    {
      _subscribers.Remove(subscription);
    }
  }

  /// <summary>One open stream: the areas it has not read yet, in the order they first changed, and a wake-up signal.</summary>
  public sealed class Subscription(ChangeFeed feed) : IDisposable
  {
    private readonly Lock _gate = new();
    private readonly List<string> _pending = [];
    private readonly Channel<bool> _signal = Channel.CreateBounded<bool>(new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite });

    /// <summary>
    /// The changed areas in batches as they come, until <paramref name="ct"/> is cancelled; then
    /// the sequence ends instead of throwing, so a stream ends cleanly when the backend stops.
    /// When nothing changed for <paramref name="quiet"/>, an empty batch says so, for the stream to
    /// send a keep-alive (REQ-030 AC4). Without <paramref name="quiet"/> it only waits.
    /// </summary>
    public async IAsyncEnumerable<IReadOnlyList<string>> ReadAllAsync(TimeSpan? quiet = null, [EnumeratorCancellation] CancellationToken ct = default)
    {
      while (await WaitAsync(quiet, ct) is var woken and not Wake.Stopped)
      {
        yield return woken == Wake.Changed ? Take() : [];
      }
    }

    public void Dispose() => feed.Unsubscribe(this);

    internal void Add(IReadOnlyList<string> areas)
    {
      lock (_gate)
      {
        _pending.AddRange(areas.Where(a => !_pending.Contains(a)));
      }

      _signal.Writer.TryWrite(true);
    }

    private List<string> Take()
    {
      lock (_gate)
      {
        var taken = _pending.ToList();
        _pending.Clear();
        return taken;
      }
    }

    private enum Wake { Changed, Quiet, Stopped }

    private async Task<Wake> WaitAsync(TimeSpan? quiet, CancellationToken ct)
    {
      using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
      if (quiet is { } after)
      {
        timeout.CancelAfter(after);
      }

      try
      {
        if (!await _signal.Reader.WaitToReadAsync(timeout.Token))
        {
          return Wake.Stopped;
        }

        _signal.Reader.TryRead(out _);
        return Wake.Changed;
      }
      catch (OperationCanceledException)
      {
        return ct.IsCancellationRequested ? Wake.Stopped : Wake.Quiet;
      }
    }
  }
}
