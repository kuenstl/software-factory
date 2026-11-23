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

  /// <summary>Where the mirror is now, without contacting Bitbucket; <c>null</c> before the first refresh.</summary>
  Task<SourceSnapshot?> PeekAsync(CancellationToken ct = default);
}
