namespace Factory.Web.Hosting;

/// <summary>
/// What the agent is doing for one request, as the chat shows it instead of a bare "Thinking…"
/// (REQ-002 AC28, ADR-0080).
/// </summary>
/// <param name="Step">What the factory asked the agent to do, e.g. "Reading the code".</param>
/// <param name="Detail">The agent's latest tool use in that step, e.g. "Reading src/Thermostat.cs"; <c>null</c> before the first.</param>
/// <param name="Actions">How many tool uses the agent made in this request so far.</param>
/// <param name="StartedAt">When the request began.</param>
public sealed record AgentActivityState(string Step, string? Detail, int Actions, DateTimeOffset StartedAt);

/// <summary>
/// The agent activity of the requests in progress, keyed by an id the page chose and sent in the
/// <see cref="Header"/> header (REQ-002 AC28, ADR-0080). Held in memory: an entry lives only while
/// its request runs. The request's entry is found through an async-local, as a logging scope is, so
/// the refinement service and its agent need no extra parameters to report what they do.
/// </summary>
public sealed class AgentActivities(TimeProvider time)
{
  /// <summary>The request header that names the entry a write request reports to.</summary>
  public const string Header = "X-Factory-Activity";

  /// <summary>At most this many requests are followed at once; a request beyond it reports nothing.</summary>
  public const int MaxEntries = 100;

  /// <summary>The longest step or detail text kept; longer text is cut with an ellipsis.</summary>
  public const int MaxText = 160;

  private static readonly AsyncLocal<Entry?> Current = new();

  private readonly Lock _gate = new();
  private readonly Dictionary<string, Entry> _entries = new(StringComparer.Ordinal);

  /// <summary>Whether <paramref name="key"/> can name an entry: 1 to 64 ASCII letters, digits or hyphens.</summary>
  public static bool IsKey(string? key) =>
    key is { Length: > 0 and <= 64 } && key.All(c => char.IsAsciiLetterOrDigit(c) || c == '-');

  /// <summary>What the request named <paramref name="key"/> is doing, or <c>null</c> when none runs.</summary>
  public AgentActivityState? Of(string key)
  {
    lock (_gate)
    {
      return _entries.GetValueOrDefault(key)?.State;
    }
  }

  /// <summary>
  /// Follows the current request under <paramref name="key"/> until the result is disposed: from
  /// now on <see cref="Step"/> and <see cref="Details"/> report to it. A key already followed, or one
  /// past <see cref="MaxEntries"/>, follows nothing.
  /// </summary>
  public IDisposable Follow(string key)
  {
    var entry = new Entry(this, key, new AgentActivityState("Thinking", null, 0, time.GetUtcNow()));
    lock (_gate)
    {
      if (_entries.Count >= MaxEntries || !_entries.TryAdd(key, entry))
      {
        // Nor does it report to an entry it inherited from the flow that started it.
        Current.Value = null;
        return NoEntry.Instance;
      }
    }

    Current.Value = entry;
    return entry;
  }

  /// <summary>The current request moves on to <paramref name="step"/>; its detail starts empty again.</summary>
  public void Step(string step)
  {
    if (Current.Value is { } entry)
    {
      Update(entry, s => s with { Step = Cut(step), Detail = null });
    }
  }

  /// <summary>
  /// Where the agent of the current request reports its tool uses, or <c>null</c> when the request is
  /// not followed. Bound to the request, so a runtime may report from any thread.
  /// </summary>
  public IProgress<string>? Details => Current.Value is { } entry ? new DetailReporter(this, entry) : null;

  private void Update(Entry entry, Func<AgentActivityState, AgentActivityState> change)
  {
    lock (_gate)
    {
      if (ReferenceEquals(_entries.GetValueOrDefault(entry.Key), entry))
      {
        entry.State = change(entry.State);
      }
    }
  }

  private void End(Entry entry)
  {
    lock (_gate)
    {
      if (ReferenceEquals(_entries.GetValueOrDefault(entry.Key), entry))
      {
        _entries.Remove(entry.Key);
      }
    }
  }

  private static string Cut(string text)
  {
    var line = text.ReplaceLineEndings(" ").Trim();
    return line.Length <= MaxText ? line : string.Concat(line.AsSpan(0, MaxText - 1), "…");
  }

  private sealed class Entry(AgentActivities owner, string key, AgentActivityState state) : IDisposable
  {
    public string Key { get; } = key;

    public AgentActivityState State { get; set; } = state;

    public void Dispose() => owner.End(this);
  }

  private sealed class DetailReporter(AgentActivities owner, Entry entry) : IProgress<string>
  {
    public void Report(string value) =>
      owner.Update(entry, s => s with { Detail = Cut(value), Actions = s.Actions + 1 });
  }

  private sealed class NoEntry : IDisposable
  {
    public static readonly NoEntry Instance = new();

    public void Dispose()
    {
    }
  }
}
