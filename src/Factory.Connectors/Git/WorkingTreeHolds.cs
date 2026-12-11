namespace Factory.Connectors.Git;

/// <summary>
/// The readers holding a working tree (REQ-021 AC8): <see cref="Released"/> completes when no hold
/// is left. The source mirror waits for it before it changes the tree.
/// </summary>
public sealed class WorkingTreeHolds
{
  private readonly object _lock = new();
  private int _count;
  private TaskCompletionSource _released = Completed();

  /// <summary>Completes when every hold taken so far has been disposed.</summary>
  public Task Released
  {
    get
    {
      lock (_lock)
      {
        return _released.Task;
      }
    }
  }

  /// <summary>Takes a hold; disposing it more than once releases it once.</summary>
  public IAsyncDisposable Take()
  {
    lock (_lock)
    {
      if (_count++ == 0)
      {
        _released = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
      }
    }

    return new Hold(this);
  }

  private void Release()
  {
    lock (_lock)
    {
      if (--_count == 0)
      {
        _released.TrySetResult();
      }
    }
  }

  private static TaskCompletionSource Completed()
  {
    var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    completed.SetResult();
    return completed;
  }

  private sealed class Hold(WorkingTreeHolds holds) : IAsyncDisposable
  {
    private int _disposed;

    public ValueTask DisposeAsync()
    {
      if (Interlocked.Exchange(ref _disposed, 1) == 0)
      {
        holds.Release();
      }

      return ValueTask.CompletedTask;
    }
  }
}
