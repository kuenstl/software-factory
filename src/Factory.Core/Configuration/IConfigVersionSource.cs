namespace Factory.Core.Configuration;

/// <summary>
/// Extension point: which version of <c>factory/</c> a run used (REQ-010 AC2,
/// AC6, QUAL-007). The orchestrator's implementation asks git.
/// </summary>
public interface IConfigVersionSource
{
  /// <summary>
  /// The last commit that touched <paramref name="directory"/>, suffixed
  /// <see cref="DirtySuffix"/> when it has uncommitted changes, or
  /// <see cref="Unversioned"/> when it is not in a git repository.
  /// </summary>
  Task<string> GetVersionAsync(string directory, CancellationToken ct = default);

  public const string DirtySuffix = "-dirty";

  public const string Unversioned = "unversioned";
}
