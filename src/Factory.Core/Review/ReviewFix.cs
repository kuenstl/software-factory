using System.Text;
using Factory.Core.Configuration;
using Factory.Core.Domain;

namespace Factory.Core.Review;

/// <summary>The rules of a review fix (REQ-nj7d): which findings it takes, what it is told, what guards it. Pure.</summary>
public static class ReviewFix
{
  /// <summary>
  /// The findings a review fix can take (REQ-nj7d business rules): accepted or posted, and not taken by a review fix
  /// run that pushed (<paramref name="pushedFixRuns"/>). A finding taken by a run that failed is offered again.
  /// </summary>
  /// <param name="acceptanceFiles">The paths that grade the pull request's runs (REQ-qj87 AC9): files, or folders ending
  /// in <c>/</c>. A finding on one of them is left to a person, not to a review fix (REQ-nj7d AC10).</param>
  public static List<ReviewFinding> LeftToFix(IEnumerable<ReviewFinding> findings, IReadOnlySet<int> pushedFixRuns, IReadOnlyCollection<string>? acceptanceFiles = null) =>
    Open(findings, pushedFixRuns).Where(f => !IsAcceptanceFile(f.FilePath, acceptanceFiles)).ToList();

  /// <summary>
  /// The findings that would be left to fix but are about the factory's acceptance files (REQ-nj7d AC10): a person
  /// changes those on the branch.
  /// </summary>
  public static List<ReviewFinding> OnAcceptanceFiles(IEnumerable<ReviewFinding> findings, IReadOnlySet<int> pushedFixRuns, IReadOnlyCollection<string>? acceptanceFiles) =>
    Open(findings, pushedFixRuns).Where(f => IsAcceptanceFile(f.FilePath, acceptanceFiles)).ToList();

  /// <summary>Whether a path is one of the acceptance files, or inside one of their folders (ending in <c>/</c>).</summary>
  public static bool IsAcceptanceFile(string path, IReadOnlyCollection<string>? acceptanceFiles) =>
    acceptanceFiles?.Any(a => a.EndsWith('/') ? path.StartsWith(a, StringComparison.Ordinal) : path == a) == true;

  private static IEnumerable<ReviewFinding> Open(IEnumerable<ReviewFinding> findings, IReadOnlySet<int> pushedFixRuns) => findings
    .Where(f => f.Status is FindingStatus.Accepted or FindingStatus.Posted)
    .Where(f => f.FixRunId is not { } run || !pushedFixRuns.Contains(run))
    .OrderBy(f => f.FilePath, StringComparer.Ordinal)
    .ThenBy(f => f.Line);

  /// <summary>
  /// The files a pull request's diff adds against its base branch (REQ-nj7d AC12): a review fix may remove assertions
  /// from those of them that are tests.
  /// </summary>
  public static IReadOnlySet<string> AddedFiles(string pullRequestDiff) =>
    Guard.UnifiedDiff.Parse(pullRequestDiff).Where(f => f.OldPath is null && f.NewPath is not null).Select(f => f.NewPath!).ToHashSet(StringComparer.Ordinal);

  /// <summary>The findings as the bundle's <c>findings.md</c> gives them (REQ-nj7d AC3): one bullet each.</summary>
  public static string Markdown(IEnumerable<ReviewFinding> findings)
  {
    var text = new StringBuilder();
    foreach (var finding in findings)
    {
      text.Append("- `").Append(finding.FilePath).Append("` line ").Append(finding.Line)
        .Append(": ").Append(finding.Severity).Append(", ").Append(finding.Category)
        .Append(": ").Append(finding.Reason.ReplaceLineEndings(" ")).Append('\n');
    }

    return text.ToString();
  }

  /// <summary>
  /// The rules the patch guard checks a review fix with (REQ-nj7d AC4): the review fix run type with the protected
  /// paths of the run type that opened the pull request added, so a fix cannot change what the first run could not.
  /// </summary>
  public static RunTypeConfig GuardRules(RunTypeConfig fix, RunTypeConfig? opener) => opener is null
    ? fix
    : fix with { ProtectedPaths = fix.ProtectedPaths.Concat(opener.ProtectedPaths).Distinct(StringComparer.Ordinal).ToList() };
}
