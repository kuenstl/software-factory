using Factory.Core.Execution;

namespace Factory.Web.Hosting;

/// <summary>What a running run is doing, as its page shows it (REQ-006 AC11).</summary>
/// <param name="Phase">The step the run is in, in words.</param>
/// <param name="PhaseStartedAt">When that step began.</param>
/// <param name="StartedAt">When the run began.</param>
/// <param name="Tokens">The tokens the agent used so far; <c>null</c> while the executor reported none.</param>
/// <param name="Trajectory">The last <see cref="TrajectoryStore.ShownLines"/> lines of the trajectory so far, oldest first.</param>
/// <param name="TrajectoryLines">How many lines the trajectory holds so far.</param>
public sealed record RunProgressState(string Phase, DateTimeOffset PhaseStartedAt, DateTimeOffset StartedAt, long? Tokens, IReadOnlyList<string> Trajectory, int TrajectoryLines);

/// <summary>
/// The progress of the runs going now (REQ-006 AC11, ADR-0084). Held in memory like a plan write's
/// (ADR-0076): it lasts as long as the run, and the stored result is the run's record. A change of
/// phase announces the <c>progress</c> area at once (REQ-030); lines and tokens at most once per
/// <see cref="Quiet"/>, so a busy agent does not make every open page read the run again and again.
/// </summary>
public sealed class RunProgress(ChangeFeed feed, TimeProvider time)
{
  /// <summary>The area the run's page depends on while the run runs.</summary>
  public const string Area = "progress";

  /// <summary>The phases the orchestrator itself reports around the executor's.</summary>
  public static class Phases
  {
    public const string Bundle = "building the context bundle";
    public const string Source = "updating the source mirror";
    public const string Guard = "checking the patch";
    public const string Verify = "verifying on a clean checkout";
    public const string Critics = "the critics review the patch";
    public const string Publish = "publishing";
  }

  /// <summary>The shortest time between two announcements of lines or tokens.</summary>
  public static readonly TimeSpan Quiet = TimeSpan.FromSeconds(1);

  private readonly Lock _gate = new();
  private readonly Dictionary<int, Tracker> _runs = [];
  private DateTimeOffset _announced = DateTimeOffset.MinValue;
  private ITimer? _pending;

  /// <summary>The progress of the run, or <c>null</c> when it is not running in this backend.</summary>
  public RunProgressState? Of(int runId)
  {
    lock (_gate)
    {
      return _runs.GetValueOrDefault(runId)?.State();
    }
  }

  /// <summary>Starts following the run; <see cref="End"/> forgets it.</summary>
  public IExecutionProgress Start(int runId, string phase)
  {
    var now = time.GetUtcNow();
    var tracker = new Tracker(this, phase, now);
    lock (_gate)
    {
      _runs[runId] = tracker;
    }

    Announce();
    return tracker;
  }

  /// <summary>Forgets the run's progress: its result is stored now.</summary>
  public void End(int runId)
  {
    lock (_gate)
    {
      if (!_runs.Remove(runId))
      {
        return;
      }
    }

    Announce();
  }

  private DateTimeOffset Now => time.GetUtcNow();

  private void Announce()
  {
    lock (_gate)
    {
      _announced = time.GetUtcNow();
      _pending?.Dispose();
      _pending = null;
    }

    feed.Publish([Area]);
  }

  // At most one announcement per Quiet; a change inside it is announced when it is over.
  private void AnnounceSoon()
  {
    TimeSpan wait;
    lock (_gate)
    {
      if (_pending is not null)
      {
        return;
      }

      wait = _announced + Quiet - time.GetUtcNow();
      if (wait > TimeSpan.Zero)
      {
        _pending = time.CreateTimer(_ => Announce(), null, wait, Timeout.InfiniteTimeSpan);
        return;
      }
    }

    Announce();
  }

  private sealed class Tracker(RunProgress owner, string phase, DateTimeOffset startedAt) : IExecutionProgress
  {
    private readonly Lock _gate = new();
    private readonly Queue<string> _tail = new();
    private readonly DateTimeOffset _startedAt = startedAt;
    private string _phase = phase;
    private DateTimeOffset _phaseStartedAt = startedAt;
    private long? _tokens;
    private int _lines;

    public RunProgressState State()
    {
      lock (_gate)
      {
        return new RunProgressState(_phase, _phaseStartedAt, _startedAt, _tokens, _tail.ToList(), _lines);
      }
    }

    public void Phase(string phase)
    {
      lock (_gate)
      {
        if (_phase == phase)
        {
          return;
        }

        _phase = phase;
        _phaseStartedAt = owner.Now;
      }

      owner.Announce();
    }

    public void Line(string trajectoryLine)
    {
      lock (_gate)
      {
        var line = trajectoryLine.ReplaceLineEndings(" ");
        _tail.Enqueue(line.Length <= TrajectoryStore.MaxLineLength ? line : line[..TrajectoryStore.MaxLineLength] + "…");
        if (_tail.Count > TrajectoryStore.ShownLines)
        {
          _tail.Dequeue();
        }

        _lines++;
      }

      owner.AnnounceSoon();
    }

    public void Tokens(long total)
    {
      lock (_gate)
      {
        _tokens = total;
      }

      owner.AnnounceSoon();
    }
  }
}
