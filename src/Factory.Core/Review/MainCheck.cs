namespace Factory.Core.Review;

/// <summary>How a factory pull request stands against the base branch's head (REQ-s7r2 AC3).</summary>
public enum MainState
{
  /// <summary>Its base commit is the base branch's head.</summary>
  UpToDate,

  /// <summary>Behind the head, and it merges without a conflict.</summary>
  BehindClean,

  /// <summary>Behind the head, and some files conflict.</summary>
  BehindConflicts,

  /// <summary>The check could not answer; <see cref="MainCheck.Reason"/> says why.</summary>
  NotChecked,
}

/// <summary>The result of checking a pull request against the current main (REQ-s7r2).</summary>
/// <param name="MainCommit">The base branch's head the pull request was checked against.</param>
/// <param name="CommitsBehind">Commits on the base branch since the pull request's base commit.</param>
/// <param name="Conflicts">The files that conflict, in git's order.</param>
/// <param name="Reason">Why the check could not answer, for <see cref="MainState.NotChecked"/>.</param>
public sealed record MainCheck(MainState State, string MainCommit, int CommitsBehind, IReadOnlyList<string> Conflicts, string? Reason = null)
{
  /// <summary>A check that could not answer.</summary>
  public static MainCheck NotChecked(string mainCommit, string reason) => new(MainState.NotChecked, mainCommit, 0, [], reason);

  /// <summary>The state from what git reported (REQ-s7r2 AC3).</summary>
  public static MainCheck From(string mainCommit, int commitsBehind, IReadOnlyList<string> conflicts) =>
    conflicts.Count > 0 ? new(MainState.BehindConflicts, mainCommit, commitsBehind, conflicts)
    : commitsBehind == 0 ? new(MainState.UpToDate, mainCommit, 0, [])
    : new(MainState.BehindClean, mainCommit, commitsBehind, []);

  /// <summary>
  /// The conflicting files in the output of <c>git merge-tree --write-tree --name-only --no-messages</c>:
  /// the first line is the merged tree, each further line a conflicting file. Empty lines are skipped.
  /// </summary>
  public static IReadOnlyList<string> ConflictsIn(string mergeTreeOutput) =>
    mergeTreeOutput.Replace("\r", "").Split('\n')
      .Skip(1)
      .Where(line => line.Length > 0)
      .Distinct(StringComparer.Ordinal)
      .ToList();
}

/// <summary>
/// Extension point: checks a pull request's diff against the base branch's head in a clean clone of the
/// local source mirror (REQ-s7r2 AC2). Implementation: <c>GitMainCheck</c>.
/// </summary>
public interface IMainCheck
{
  /// <param name="sourceRepository">The local source mirror.</param>
  /// <param name="baseCommit">The commit the pull request's diff applies to.</param>
  /// <param name="mainCommit">The base branch's head in the mirror.</param>
  /// <param name="patch">The pull request's diff.</param>
  /// <param name="directory">A folder the check may create and use; the caller removes it.</param>
  Task<MainCheck> CheckAsync(string sourceRepository, string baseCommit, string mainCommit, string patch, string directory, CancellationToken ct = default);
}
