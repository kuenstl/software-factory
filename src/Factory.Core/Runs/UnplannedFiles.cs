using Factory.Core.Guard;

namespace Factory.Core.Runs;

/// <summary>
/// The files a patch changed that the approved plan does not list (REQ-006 AC8): a signal for the
/// reviewer that the agent wandered outside its plan, not a failed check.
/// </summary>
public static class UnplannedFiles
{
  /// <summary>
  /// Every path <paramref name="patch"/> adds, changes, deletes or renames (both paths of a rename) that is
  /// not in <paramref name="planFiles"/>, each once, in patch order. Empty when there are no plan files to
  /// compare against.
  /// </summary>
  public static List<string> Of(string patch, IReadOnlyList<string> planFiles)
  {
    if (planFiles.Count == 0)
    {
      return [];
    }

    var planned = planFiles.Select(f => f.Trim()).ToHashSet(StringComparer.Ordinal);
    return UnifiedDiff.Parse(patch)
      .SelectMany(f => new[] { f.OldPath, f.NewPath })
      .OfType<string>()
      .Where(path => !planned.Contains(path))
      .Distinct(StringComparer.Ordinal)
      .ToList();
  }
}
