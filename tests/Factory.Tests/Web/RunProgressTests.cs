using Factory.Tests.Support;
using Factory.Web.Hosting;

namespace Factory.Tests.Web;

/// <summary>REQ-006 AC11, ADR-0083: a running run's progress, held in memory and announced on the change feed.</summary>
public sealed class RunProgressTests
{
  private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);
  private readonly ChangeFeed _feed = new();
  private readonly ManualTimeProvider _time = new();

  private RunProgress Progress() => new(_feed, _time);

  [Fact]
  public void Of_WhenTheRunReportedPhaseLinesAndTokens_ShouldShowThem()
  {
    var progress = Progress();
    var run = progress.Start(7, RunProgress.Phases.Bundle);
    _time.Advance(TimeSpan.FromSeconds(30));

    run.Phase("agent working");
    run.Line("{\"seq\":1}");
    run.Line("{\"seq\":2}");
    run.Tokens(1_500);

    var state = progress.Of(7)!;
    Assert.Equal(("agent working", FixedTimeProvider.DefaultNow.AddSeconds(30), FixedTimeProvider.DefaultNow, 1_500L), (state.Phase, state.PhaseStartedAt, state.StartedAt, state.Tokens!.Value));
    Assert.Equal(["{\"seq\":1}", "{\"seq\":2}"], state.Trajectory);
    Assert.Equal(2, state.TrajectoryLines);
  }

  [Fact]
  public void Of_WhenTheTrajectoryIsLong_ShouldKeepItsLastLinesEachCut()
  {
    var progress = Progress();
    var run = progress.Start(7, RunProgress.Phases.Bundle);

    for (var i = 1; i <= TrajectoryStore.ShownLines + 5; i++)
    {
      run.Line(i == TrajectoryStore.ShownLines + 5 ? new string('x', TrajectoryStore.MaxLineLength + 10) : $"line {i}");
    }

    var state = progress.Of(7)!;
    Assert.Equal(TrajectoryStore.ShownLines + 5, state.TrajectoryLines);
    Assert.Equal(TrajectoryStore.ShownLines, state.Trajectory.Count);
    Assert.Equal("line 6", state.Trajectory[0]);
    Assert.Equal(new string('x', TrajectoryStore.MaxLineLength) + "…", state.Trajectory[^1]);
  }

  [Fact]
  public void Of_WhenTheRunEndedOrNeverStarted_ShouldBeNull()
  {
    var progress = Progress();
    progress.Start(7, RunProgress.Phases.Bundle);

    progress.End(7);

    Assert.Null(progress.Of(7));
    Assert.Null(progress.Of(8));
  }

  [Fact]
  public async Task Phase_WhenItChanges_ShouldAnnounceTheProgressAreaAtOnce()
  {
    var progress = Progress();
    using var subscription = _feed.Subscribe();
    var run = progress.Start(7, RunProgress.Phases.Bundle);
    Assert.Equal([RunProgress.Area], await ChangeFeedTests.ReadAsync(subscription, 1));

    run.Phase("agent working");

    Assert.Equal([RunProgress.Area], await ChangeFeedTests.ReadAsync(subscription, 1));
  }

  [Fact]
  public async Task Line_WhenTheLastAnnouncementIsRecent_ShouldAnnounceOnceTheQuietTimeIsOver()
  {
    var progress = Progress();
    using var subscription = _feed.Subscribe();
    await using var reader = subscription.ReadAllAsync().GetAsyncEnumerator();
    var run = progress.Start(7, RunProgress.Phases.Bundle);
    Assert.Equal([RunProgress.Area], await NextAsync(reader));

    run.Line("{\"seq\":1}");
    run.Line("{\"seq\":2}");
    run.Tokens(10);
    // Nothing of the lines is announced yet: the next batch holds only what this test publishes.
    _feed.Publish(["audit"]);
    Assert.Equal(["audit"], await NextAsync(reader));

    Assert.Equal([RunProgress.Quiet], _time.Timers.Select(t => t.Due));
    _time.Timers.Single().Fire();

    Assert.Equal([RunProgress.Area], await NextAsync(reader));
  }

  [Fact]
  public async Task Line_WhenTheQuietTimeIsOver_ShouldAnnounceAtOnce()
  {
    var progress = Progress();
    using var subscription = _feed.Subscribe();
    await using var reader = subscription.ReadAllAsync().GetAsyncEnumerator();
    var run = progress.Start(7, RunProgress.Phases.Bundle);
    Assert.Equal([RunProgress.Area], await NextAsync(reader));
    _time.Advance(RunProgress.Quiet);

    run.Line("{\"seq\":1}");

    Assert.Equal([RunProgress.Area], await NextAsync(reader));
    Assert.Empty(_time.Timers);
  }

  private static async Task<IReadOnlyList<string>> NextAsync(IAsyncEnumerator<IReadOnlyList<string>> reader)
  {
    Assert.True(await reader.MoveNextAsync().AsTask().WaitAsync(Patience));
    return reader.Current;
  }

  /// <summary>A clock that only moves when a test moves it, with timers the test fires.</summary>
  private sealed class ManualTimeProvider : TimeProvider
  {
    private DateTimeOffset _now = FixedTimeProvider.DefaultNow;

    public List<ManualTimer> Timers { get; } = [];

    public override DateTimeOffset GetUtcNow() => _now;

    public void Advance(TimeSpan by) => _now += by;

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
      var timer = new ManualTimer(this, () => callback(state), dueTime);
      Timers.Add(timer);
      return timer;
    }

    public sealed class ManualTimer(ManualTimeProvider owner, Action callback, TimeSpan due) : ITimer
    {
      public TimeSpan Due => due;

      public void Fire() => callback();

      public bool Change(TimeSpan dueTime, TimeSpan period) => true;

      public void Dispose() => owner.Timers.Remove(this);

      public ValueTask DisposeAsync()
      {
        Dispose();
        return ValueTask.CompletedTask;
      }
    }
  }
}
