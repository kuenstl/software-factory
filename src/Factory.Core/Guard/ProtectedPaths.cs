namespace Factory.Core.Guard;

/// <summary>
/// The one rule for protected paths, used by the patch guard (REQ-012 AC6) and by the
/// executors' tool policy (REQ-014 AC6), so both decide the same way: a protected folder
/// such as <c>factory/</c> and a protected file such as <c>AGENTS.md</c> match in any
/// folder, and <c>*.runsettings</c> matches every file with that extension. Case is ignored,
/// because the orchestrator may run on a file system that ignores it.
/// </summary>
public static class ProtectedPaths
{
  /// <summary>The first protected path <paramref name="path"/> is under, or <c>null</c>.</summary>
  /// <param name="path">A repository-relative path with <c>/</c> separators.</param>
  public static string? Hit(string path, IEnumerable<string> protectedPaths) =>
    protectedPaths.FirstOrDefault(p => IsUnder(path.Replace('\\', '/'), p.Replace('\\', '/')));

  /// <summary>Whether <paramref name="path"/> is in, or is, a <c>.git</c> folder: git's own files, which no patch or agent may change.</summary>
  public static bool IsGitMetadata(string path) =>
    path.Replace('\\', '/').Split('/').Any(part => part.Equals(".git", StringComparison.OrdinalIgnoreCase));

  private static bool IsUnder(string path, string protectedPath) =>
    protectedPath.StartsWith("*.", StringComparison.Ordinal)
      ? path.EndsWith(protectedPath[1..], StringComparison.OrdinalIgnoreCase)
      : protectedPath.EndsWith('/')
      ? path.StartsWith(protectedPath, StringComparison.OrdinalIgnoreCase)
        || path.Contains("/" + protectedPath, StringComparison.OrdinalIgnoreCase)
        || (path + "/").Equals(protectedPath, StringComparison.OrdinalIgnoreCase)
        || (path + "/").EndsWith("/" + protectedPath, StringComparison.OrdinalIgnoreCase)
      : path.Equals(protectedPath, StringComparison.OrdinalIgnoreCase)
        || path.EndsWith("/" + protectedPath, StringComparison.OrdinalIgnoreCase); // e.g. AGENTS.md in any folder
}
