namespace Factory.Web.Hosting;

/// <summary>
/// Why planned runs wait for a run that changes the same files (REQ-bzw6 AC6, ADR-c4wf). Worked out again
/// at every scheduler tick and held in memory, like a run's progress (ADR-0076); nothing is stored.
/// </summary>
public sealed class RunWaits
{
  private readonly Lock _gate = new();
  private readonly Dictionary<int, string> _reasons = [];

  /// <summary>Why the run waits, or <c>null</c> when it does not.</summary>
  public string? Of(int runId)
  {
    lock (_gate)
    {
      return _reasons.GetValueOrDefault(runId);
    }
  }

  /// <summary>Records why a run waits now.</summary>
  public void Set(int runId, string reason)
  {
    lock (_gate)
    {
      _reasons[runId] = reason;
    }
  }

  /// <summary>Forgets the run: it starts or no longer waits.</summary>
  public void Clear(int runId)
  {
    lock (_gate)
    {
      _reasons.Remove(runId);
    }
  }

  /// <summary>Forgets every run that is no longer planned.</summary>
  public void KeepOnly(IReadOnlyCollection<int> plannedRunIds)
  {
    lock (_gate)
    {
      foreach (var id in _reasons.Keys.Where(id => !plannedRunIds.Contains(id)).ToList())
      {
        _reasons.Remove(id);
      }
    }
  }
}
