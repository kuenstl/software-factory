namespace Factory.Core.Ports;

/// <summary>A local repository at a known commit.</summary>
public sealed record SourceSnapshot(string Path, string Commit);

/// <summary>
/// Extension point: the local git repository the orchestrator keeps in sync with
/// Bitbucket (ADR-0010). Executors clone workspaces from it and verification
/// clones checkouts from it; neither needs a token.
/// </summary>
public interface ISourceMirror
{
  /// <summary>Brings the mirror up to date with <paramref name="branch"/> and returns its head.</summary>
  Task<SourceSnapshot> RefreshAsync(string branch, CancellationToken ct = default);

  /// <summary>
  /// Keeps the working tree as it is until the returned hold is disposed: a refresh waits for every
  /// hold, and a new hold waits for a running refresh. For readers of the working tree itself, such as
  /// the refinement agent (REQ-002 AC24); clones from the mirror need no hold.
  /// </summary>
  Task<IAsyncDisposable> HoldAsync(CancellationToken ct = default);
}
