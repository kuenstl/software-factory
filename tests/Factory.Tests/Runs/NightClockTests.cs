using Factory.Core.Runs;
using static Factory.Tests.Runs.NightTestData;

namespace Factory.Tests.Runs;

public class NightClockTests
{
  [Fact]
  public void NightOf_WhenItIsAfternoon_ShouldBeTonight() => Assert.Equal(new DateOnly(2026, 11, 19), NightClock.NightOf(At(19, 15), Window));

  [Fact]
  public void NightOf_WhenItIsEarlyMorning_ShouldBeTheNightThatStartedYesterday() => Assert.Equal(new DateOnly(2026, 11, 19), NightClock.NightOf(At(20, 3), Window));

  [Theory]
  [InlineData(19, 22, 0, true)]
  [InlineData(20, 5, 59, true)]
  [InlineData(20, 6, 0, false)]
  [InlineData(19, 21, 59, false)]
  public void IsInWindow_WhenTheTimeIsAroundTheEdges_ShouldIncludeStartAndExcludeEnd(int day, int hour, int minute, bool expected) =>
    Assert.Equal(expected, NightClock.IsInWindow(At(day, hour, minute), Window, new DateOnly(2026, 11, 19)));
}
