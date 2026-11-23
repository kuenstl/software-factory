namespace Factory.Core.Ports;

/// <summary>Where a ticket's card goes as the factory works on it (REQ-017 AC3).</summary>
public enum BoardStage
{
  /// <summary>The refinement was approved.</summary>
  Refined,

  /// <summary>The factory opened its pull request.</summary>
  InReview,
}

/// <summary>
/// Extension point: a board whose columns show where tickets stand (a GitHub Projects board).
/// Implementations: <c>GitHubProjectBoard</c>, <c>InMemoryBoard</c> (demo, tests), <see cref="NoBoard"/>.
/// </summary>
public interface ITicketBoard
{
  /// <summary>Outbound write: moves the ticket's card to the column configured for <paramref name="stage"/>.</summary>
  /// <returns>The column it moved to, or <c>null</c> when no column is configured for the stage.</returns>
  /// <exception cref="KeyNotFoundException">The ticket is not on the board.</exception>
  Task<string?> MoveAsync(string issueKey, BoardStage stage, CancellationToken ct = default);
}

/// <summary>For trackers without a board (Jira): nothing moves.</summary>
public sealed class NoBoard : ITicketBoard
{
  public Task<string?> MoveAsync(string issueKey, BoardStage stage, CancellationToken ct = default) => Task.FromResult<string?>(null);
}
