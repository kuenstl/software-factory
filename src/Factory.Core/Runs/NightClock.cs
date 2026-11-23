using Factory.Core.Configuration;

namespace Factory.Core.Runs;

/// <summary>
/// Night arithmetic (REQ-003, REQ-004). A night is named by the date its
/// window starts; a window may wrap past midnight (22:00–06:00).
/// </summary>
public static class NightClock
{
  /// <summary>The night <paramref name="local"/> belongs to; during the day that is tonight.</summary>
  public static DateOnly NightOf(DateTimeOffset local, NightWindow window)
  {
    var date = DateOnly.FromDateTime(local.DateTime);
    var time = TimeOnly.FromDateTime(local.DateTime);
    var wraps = window.End <= window.Start;
    return wraps
      ? (time < window.End ? date.AddDays(-1) : date)
      : (time >= window.End ? date.AddDays(1) : date);
  }

  /// <summary>Whether <paramref name="local"/> lies inside the window of <paramref name="night"/>.</summary>
  public static bool IsInWindow(DateTimeOffset local, NightWindow window, DateOnly night)
  {
    var start = night.ToDateTime(window.Start);
    var end = (window.End <= window.Start ? night.AddDays(1) : night).ToDateTime(window.End);
    return local.DateTime >= start && local.DateTime < end;
  }
}
