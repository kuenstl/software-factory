namespace Factory.Web.Hosting;

/// <summary>The step a plan write is on (REQ-034 AC12).</summary>
public enum PlanWritingStep
{
  /// <summary>Another plan is being written; this one waits its turn.</summary>
  Waiting,

  /// <summary>Step 1 of 2: the agent researches the code.</summary>
  Research,

  /// <summary>Step 2 of 2: the agent plans the tasks.</summary>
  Plan,
}

/// <summary>A plan write in progress, as the plan page shows it (REQ-034 AC12).</summary>
/// <param name="Again">The write replaces a draft ("Write plan again").</param>
public sealed record PlanWritingState(PlanWritingStep Step, DateTimeOffset StartedAt, string StartedBy, bool Again);

/// <summary>
/// The plan writes in progress, one per ticket, and why the last write of a ticket failed
/// (REQ-034 AC12, ADR-0076). Held in memory: a write lasts minutes, and a restart of the backend
/// ends it before it saved anything. Every change announces the <c>plans</c> area (REQ-030).
/// </summary>
public sealed class PlanWritings(ChangeFeed feed, TimeProvider time)
{
  private readonly Lock _gate = new();
  private readonly Dictionary<string, Writing> _writing = new(StringComparer.Ordinal);
  private readonly Dictionary<string, string> _failures = new(StringComparer.Ordinal);

  /// <summary>The write of the ticket in progress, or <c>null</c>.</summary>
  public PlanWritingState? Of(string ticketKey)
  {
    lock (_gate)
    {
      return _writing.GetValueOrDefault(ticketKey)?.State;
    }
  }

  /// <summary>Why the last write of the ticket failed, until the next write starts; <c>null</c> when it did not.</summary>
  public string? FailureOf(string ticketKey)
  {
    lock (_gate)
    {
      return _failures.GetValueOrDefault(ticketKey);
    }
  }

  /// <summary>
  /// Starts following a write of the ticket at <see cref="PlanWritingStep.Waiting"/>; dispose the
  /// result when the write ends. While one is in progress for the ticket, a second write (a double
  /// click) follows nothing of its own: it shares the first one's cancellation and reports no step.
  /// </summary>
  public Writing Begin(string ticketKey, string user, bool again, CancellationToken ct)
  {
    Writing writing;
    lock (_gate)
    {
      if (_writing.GetValueOrDefault(ticketKey) is { } first)
      {
        return new Writing(this, ticketKey, null, CancellationTokenSource.CreateLinkedTokenSource(ct, first.Token));
      }

      writing = new Writing(this, ticketKey, new PlanWritingState(PlanWritingStep.Waiting, time.GetUtcNow(), user, again), CancellationTokenSource.CreateLinkedTokenSource(ct));
      _writing[ticketKey] = writing;
      _failures.Remove(ticketKey);
    }

    Announce();
    return writing;
  }

  /// <summary>Cancels the ticket's write in progress; <c>false</c> when none is.</summary>
  public bool Cancel(string ticketKey)
  {
    Writing? writing;
    lock (_gate)
    {
      writing = _writing.GetValueOrDefault(ticketKey);
    }

    if (writing is null)
    {
      return false;
    }

    writing.CancelNow();
    return true;
  }

  private void Move(Writing writing, PlanWritingStep step)
  {
    lock (_gate)
    {
      if (writing.State is null || !ReferenceEquals(_writing.GetValueOrDefault(writing.TicketKey), writing))
      {
        return;
      }

      writing.State = writing.State with { Step = step };
    }

    Announce();
  }

  private void End(Writing writing, string? failure)
  {
    lock (_gate)
    {
      if (writing.State is null || !_writing.Remove(writing.TicketKey))
      {
        return;
      }

      if (failure is not null)
      {
        _failures[writing.TicketKey] = failure;
      }
    }

    Announce();
  }

  private void Announce() => feed.Publish(["plans"]);

  /// <summary>One write of a plan: its cancellation and its step. Dispose it when the write ends.</summary>
  public sealed class Writing : IDisposable
  {
    private readonly PlanWritings _owner;
    private readonly CancellationTokenSource _cancel;
    private string? _failure;

    internal Writing(PlanWritings owner, string ticketKey, PlanWritingState? state, CancellationTokenSource cancel)
    {
      _owner = owner;
      TicketKey = ticketKey;
      State = state;
      _cancel = cancel;
    }

    internal string TicketKey { get; }

    internal PlanWritingState? State { get; set; }

    /// <summary>Cancelled by "Cancel" or by the token the write began with.</summary>
    public CancellationToken Token => _cancel.Token;

    /// <summary>"Cancel" stopped the write, as opposed to the backend stopping.</summary>
    public bool Cancelled { get; private set; }

    /// <summary>The write moved on to the next step.</summary>
    public void Step(PlanWritingStep step) => _owner.Move(this, step);

    /// <summary>The write failed; the page shows the reason until the next write.</summary>
    public void Fail(string reason) => _failure = reason;

    public void Dispose()
    {
      _owner.End(this, _failure);
      _cancel.Dispose();
    }

    internal void CancelNow()
    {
      Cancelled = true;
      _cancel.Cancel();
    }
  }
}
