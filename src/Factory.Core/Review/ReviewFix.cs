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
  public static List<ReviewFinding> LeftToFix(IEnumerable<ReviewFinding> findings, IReadOnlySet<int> pushedFixRuns) => findings
    .Where(f => f.Status is FindingStatus.Accepted or FindingStatus.Posted)
    .Where(f => f.FixRunId is not { } run || !pushedFixRuns.Contains(run))
    .OrderBy(f => f.FilePath, StringComparer.Ordinal)
    .ThenBy(f => f.Line)
    .ToList();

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
