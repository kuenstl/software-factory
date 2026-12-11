using Factory.Connectors.Git;

namespace Factory.Tests.Connectors;

/// <summary>REQ-021 AC8: a refresh of the mirror waits until every hold on its working tree is released.</summary>
public sealed class WorkingTreeHoldsTests
{
  [Fact]
  public void Released_WhenNothingIsHeld_ShouldBeCompleted()
  {
    Assert.True(new WorkingTreeHolds().Released.IsCompleted);
  }

  [Fact]
  public async Task Released_WhileAHoldIsTaken_ShouldCompleteOnlyWhenTheLastHoldIsDisposed()
  {
    var holds = new WorkingTreeHolds();
    var first = holds.Take();
    var second = holds.Take();
    var released = holds.Released;

    await first.DisposeAsync();
    var afterFirst = released.IsCompleted;
    await second.DisposeAsync();

    Assert.Equal((false, true), (afterFirst, released.IsCompleted));
  }

  [Fact]
  public async Task Take_WhenAHoldIsDisposedTwice_ShouldReleaseItOnce()
  {
    var holds = new WorkingTreeHolds();
    var first = holds.Take();
    var second = holds.Take();

    await first.DisposeAsync();
    await first.DisposeAsync();

    Assert.False(holds.Released.IsCompleted);
    await second.DisposeAsync();
    Assert.True(holds.Released.IsCompleted);
  }

  [Fact]
  public async Task Take_AfterEveryHoldWasReleased_ShouldHoldAgain()
  {
    var holds = new WorkingTreeHolds();
    await holds.Take().DisposeAsync();

    var again = holds.Take();

    Assert.False(holds.Released.IsCompleted);
    await again.DisposeAsync();
  }
}
