namespace Factory.Web.Hosting;

/// <summary>The step a check against today's code is on (REQ-002 AC35).</summary>
public enum ScenarioCheckStep
{
  /// <summary>Another check holds the machine; this one waits its turn.</summary>
  Waiting,

  /// <summary>Step 1 of 2: the mirror is refreshed and the step writer writes the step definitions.</summary>
  Steps,

  /// <summary>Step 2 of 2: the hidden scenarios run on a clean checkout of the commit.</summary>
  Scenarios,
}

/// <summary>A check against today's code in progress, as the draft shows it (REQ-002 AC35).</summary>
/// <param name="Automatic">The factory started it on its own (ADR-mj3n).</param>
/// <param name="ScenariosHash">The hidden scenarios it checks, as <c>ScenarioChecks.Hash</c> gives them.</param>
/// <param name="Commit">The commit it runs on, once the mirror is refreshed.</param>
public sealed record ScenarioCheckRunState(ScenarioCheckStep Step, DateTimeOffset StartedAt, string StartedBy, bool Automatic, string ScenariosHash, string? Commit);

/// <summary>
/// The checks against today's code in progress, one per refinement, and why the last check of a
/// refinement failed (REQ-002 AC35, ADR-mj3n). One check runs at a time; the others wait at
/// <see cref="ScenarioCheckStep.Waiting"/>. Held in memory, as plan writing (ADR-0076): a restart
/// ends the test run anyway. Every change announces the <c>refinements</c> area (REQ-030).
/// </summary>
public sealed class ScenarioCheckRuns(ChangeFeed feed, TimeProvider time)
{
  private readonly Lock _gate = new();
  private readonly Dictionary<int, Run> _running = [];
  private readonly Dictionary<int, string> _failures = [];
  private readonly SemaphoreSlim _turn = new(1, 1);

  /// <summary>The check of the refinement in progress, or <c>null</c>.</summary>
  public ScenarioCheckRunState? Of(int refinementId)
  {
    lock (_gate)
    {
      return _running.GetValueOrDefault(refinementId)?.State;
    }
  }

  /// <summary>Why the last check of the refinement failed, until the next check starts; <c>null</c> when it did not.</summary>
  public string? FailureOf(int refinementId)
  {
    lock (_gate)
    {
      return _failures.GetValueOrDefault(refinementId);
    }
  }

  /// <summary>
  /// Starts following a check of the refinement at <see cref="ScenarioCheckStep.Waiting"/>; dispose the
  /// result when the check ends. <c>null</c> while a check of the refinement is already in progress.
  /// </summary>
  public Run? TryBegin(int refinementId, string user, bool automatic, string scenariosHash, CancellationToken ct)
  {
    Run run;
    lock (_gate)
    {
      if (_running.ContainsKey(refinementId))
      {
        return null;
      }

      run = new Run(this, refinementId, new ScenarioCheckRunState(ScenarioCheckStep.Waiting, time.GetUtcNow(), user, automatic, scenariosHash, null), CancellationTokenSource.CreateLinkedTokenSource(ct));
      _running[refinementId] = run;
      _failures.Remove(refinementId);
    }

    Announce();
    return run;
  }

  /// <summary>Cancels the refinement's check in progress; <c>false</c> when none is.</summary>
  public bool Cancel(int refinementId)
  {
    Run? run;
    lock (_gate)
    {
      run = _running.GetValueOrDefault(refinementId);
    }

    if (run is null)
    {
      return false;
    }

    run.CancelNow();
    return true;
  }

  private void Move(Run run, ScenarioCheckStep step, string? commit)
  {
    lock (_gate)
    {
      if (!ReferenceEquals(_running.GetValueOrDefault(run.RefinementId), run))
      {
        return;
      }

      run.State = run.State with { Step = step, Commit = commit ?? run.State.Commit };
    }

    Announce();
  }

  private void End(Run run, string? failure)
  {
    lock (_gate)
    {
      if (!_running.Remove(run.RefinementId))
      {
        return;
      }

      if (failure is not null)
      {
        _failures[run.RefinementId] = failure;
      }
    }

    Announce();
  }

  private void Announce() => feed.Publish(["refinements"]);

  /// <summary>One check: its turn on the machine, its cancellation and its step. Dispose it when the check ends.</summary>
  public sealed class Run : IDisposable
  {
    private readonly ScenarioCheckRuns _owner;
    private readonly CancellationTokenSource _cancel;
    private string? _failure;
    private bool _hasTurn;

    internal Run(ScenarioCheckRuns owner, int refinementId, ScenarioCheckRunState state, CancellationTokenSource cancel)
    {
      _owner = owner;
      RefinementId = refinementId;
      State = state;
      _cancel = cancel;
    }

    internal int RefinementId { get; }

    internal ScenarioCheckRunState State { get; set; }

    /// <summary>Cancelled by "Cancel", by a newer draft or by the token the check began with.</summary>
    public CancellationToken Token => _cancel.Token;

    /// <summary>"Cancel" or a newer draft stopped the check, as opposed to the backend stopping.</summary>
    public bool Cancelled { get; private set; }

    /// <summary>Waits until no other check runs; the turn is given back on <see cref="Dispose"/>.</summary>
    public async Task WaitTurnAsync()
    {
      await _owner._turn.WaitAsync(Token);
      _hasTurn = true;
    }

    /// <summary>The check moved on to the next step; <paramref name="commit"/> once it is known.</summary>
    public void Step(ScenarioCheckStep step, string? commit = null) => _owner.Move(this, step, commit);

    /// <summary>The check failed; the draft shows the reason until the next check.</summary>
    public void Fail(string reason) => _failure = reason;

    public void Dispose()
    {
      if (_hasTurn)
      {
        _hasTurn = false;
        _owner._turn.Release();
      }

      _owner.End(this, _failure);
      _cancel.Dispose();
    }

    internal void CancelNow()
    {
      Cancelled = true;
      try
      {
        _cancel.Cancel();
      }
      catch (ObjectDisposedException)
      {
        // The check ended in between; there is nothing left to cancel.
      }
    }
  }
}
