namespace Factory.Tests.Support;

/// <summary>A clock that only moves when a test moves it.</summary>
public sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
{
  public static readonly DateTimeOffset DefaultNow = new(2026, 11, 19, 21, 0, 0, TimeSpan.Zero);

  private DateTimeOffset _now = now;

  public FixedTimeProvider()
    : this(DefaultNow)
  {
  }

  public override DateTimeOffset GetUtcNow() => _now;

  public void Advance(TimeSpan by) => _now += by;
}
