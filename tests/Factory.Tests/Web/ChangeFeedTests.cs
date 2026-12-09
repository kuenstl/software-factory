using Factory.Web.Hosting;

namespace Factory.Tests.Web;

public sealed class ChangeFeedTests
{
  private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

  [Fact]
  public async Task Publish_WhenAnAreaIsNotReadYet_ShouldQueueItOnce()
  {
    var feed = new ChangeFeed();
    using var subscription = feed.Subscribe();

    feed.Publish(["runs"]);
    feed.Publish(["runs", "audit"]);
    feed.Publish(["runs"]);

    Assert.Equal(["runs", "audit"], await ReadAsync(subscription, 2));
  }

  [Fact]
  public async Task Publish_WhenTheAreaWasRead_ShouldQueueItAgain()
  {
    var feed = new ChangeFeed();
    using var subscription = feed.Subscribe();
    feed.Publish(["runs"]);
    await using var reader = subscription.ReadAllAsync().GetAsyncEnumerator();
    Assert.Equal(["runs"], await NextAsync(reader));

    feed.Publish(["runs"]);

    Assert.Equal(["runs"], await NextAsync(reader));
  }

  [Fact]
  public async Task Publish_WhenThereAreSeveralSubscribers_ShouldTellEach()
  {
    var feed = new ChangeFeed();
    using var first = feed.Subscribe();
    using var second = feed.Subscribe();

    feed.Publish(["reviews"]);

    Assert.Equal(["reviews"], await ReadAsync(first, 1));
    Assert.Equal(["reviews"], await ReadAsync(second, 1));
  }

  [Fact]
  public void Publish_WhenNoAreaChanged_ShouldWakeNobody()
  {
    var feed = new ChangeFeed();
    using var subscription = feed.Subscribe();

    feed.Publish([]);

    Assert.False(subscription.ReadAllAsync().GetAsyncEnumerator().MoveNextAsync().IsCompleted);
  }

  [Fact]
  public async Task ReadAllAsync_WhenCancelled_ShouldEndWithoutThrowing()
  {
    var feed = new ChangeFeed();
    using var subscription = feed.Subscribe();
    using var stop = new CancellationTokenSource();
    await using var reader = subscription.ReadAllAsync(ct: stop.Token).GetAsyncEnumerator();
    var next = reader.MoveNextAsync().AsTask();

    await stop.CancelAsync();

    Assert.False(await next.WaitAsync(Patience));
  }

  [Fact]
  public async Task ReadAllAsync_WhenNothingChangesForAWhile_ShouldSayItWasQuiet()
  {
    var feed = new ChangeFeed();
    using var subscription = feed.Subscribe();
    await using var reader = subscription.ReadAllAsync(TimeSpan.FromMilliseconds(20)).GetAsyncEnumerator();

    Assert.Empty(await NextAsync(reader));

    feed.Publish(["audit"]);
    Assert.Equal(["audit"], await NextAsync(reader));
  }

  [Fact]
  public void Dispose_WhenCalled_ShouldStopCollecting()
  {
    var feed = new ChangeFeed();
    var subscription = feed.Subscribe();
    Assert.Equal(1, feed.SubscriberCount);

    subscription.Dispose();

    Assert.Equal(0, feed.SubscriberCount);
  }

  /// <summary>Reads exactly <paramref name="count"/> areas, or fails after a while.</summary>
  public static async Task<List<string>> ReadAsync(ChangeFeed.Subscription subscription, int count)
  {
    var areas = new List<string>();
    await using var reader = subscription.ReadAllAsync().GetAsyncEnumerator();
    while (areas.Count < count)
    {
      areas.AddRange(await NextAsync(reader));
    }

    return areas;
  }

  private static async Task<IReadOnlyList<string>> NextAsync(IAsyncEnumerator<IReadOnlyList<string>> reader)
  {
    Assert.True(await reader.MoveNextAsync().AsTask().WaitAsync(Patience));
    return reader.Current;
  }
}
