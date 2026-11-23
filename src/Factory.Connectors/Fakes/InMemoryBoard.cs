using Factory.Core.Ports;

namespace Factory.Connectors.Fakes;

/// <summary>
/// In-memory board for demo mode and tests: every ticket has a column, and moves are kept
/// (REQ-017 AC3). Thread-safe.
/// </summary>
public sealed class InMemoryBoard(IReadOnlyDictionary<BoardStage, string> columns, string startColumn = "Todo") : ITicketBoard
{
  private readonly object _gate = new();
  private readonly Dictionary<string, string> _cards = new(StringComparer.Ordinal);

  public Task<string?> MoveAsync(string issueKey, BoardStage stage, CancellationToken ct = default)
  {
    if (!columns.TryGetValue(stage, out var column) || string.IsNullOrEmpty(column))
    {
      return Task.FromResult<string?>(null);
    }

    lock (_gate)
    {
      _cards[issueKey] = column;
    }

    return Task.FromResult<string?>(column);
  }

  /// <summary>Test and demo helper: where a ticket's card is.</summary>
  public string ColumnOf(string issueKey)
  {
    lock (_gate)
    {
      return _cards.GetValueOrDefault(issueKey, startColumn);
    }
  }
}
