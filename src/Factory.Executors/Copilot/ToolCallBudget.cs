namespace Factory.Executors.Copilot;

/// <summary>
/// Counts an agent's tool calls against the run's budget (REQ-9p94): at most <paramref name="maxToolCalls"/> calls,
/// and no command asked for <paramref name="repeatsWithoutChange"/> times with no file written in between, which is
/// how a stuck agent looks from outside (rerunning the same failing tests). <c>null</c> means no limit of that kind.
/// Not thread-safe; the executor's host counts under its lock.
/// </summary>
public sealed class ToolCallBudget(int? maxToolCalls, int? repeatsWithoutChange)
{
  private readonly Dictionary<string, int> _sinceLastWrite = new(StringComparer.Ordinal);
  private int _calls;

  /// <summary>Counts one call; returns why the run must stop now, or <c>null</c>.</summary>
  /// <param name="allowed">Whether the tool policy allowed it: only an allowed write counts as a change.</param>
  public string? Count(ToolRequest request, bool allowed)
  {
    _calls++;
    if (maxToolCalls is { } max && _calls > max)
    {
      return $"the agent asked for more than {max} tool calls (maxToolCalls)";
    }

    if (request.Kind == ToolKind.Write && allowed)
    {
      _sinceLastWrite.Clear();
      return null;
    }

    if (request.Kind != ToolKind.Shell || string.IsNullOrWhiteSpace(request.Command))
    {
      return null;
    }

    var command = string.Join(' ', request.Command.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    var times = _sinceLastWrite[command] = _sinceLastWrite.GetValueOrDefault(command) + 1;
    return repeatsWithoutChange is { } repeats && times >= repeats
      ? $"the agent asked for `{command}` {times} times without changing a file (repeatsWithoutChange)"
      : null;
  }
}
