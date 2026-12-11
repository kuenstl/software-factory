using Factory.Core.Domain;

namespace Factory.Core.Review;

/// <summary>
/// What one reviewer pass gets for one hunk (REQ-007 AC3, AC10). Deliberately no
/// run report, trajectory or pull request description: the reviewer never saw
/// how the patch was written.
/// </summary>
/// <param name="Pass">1 or 2; the second pass orders the data differently.</param>
/// <param name="Instructions">factory/review/reviewer.md and the review skills.</param>
public sealed record HunkReviewRequest(
  int Pass,
  string Instructions,
  string FilePath,
  string Hunk,
  string Context,
  string SpecSection,
  IReadOnlyList<string> AcceptanceCriteria);

/// <summary>A finding as a reviewer pass proposes it.</summary>
/// <param name="Line">A line of the new file version.</param>
/// <param name="Category">bug risk, missing tests or spec deviation.</param>
/// <param name="Confidence">How sure the pass is; an answer without one counts as medium.</param>
public sealed record ProposedFinding(int Line, FindingSeverity Severity, string Reason, string Category, FindingConfidence Confidence = FindingConfidence.High);

/// <summary>A pass's answer for one hunk: its classification and its findings.</summary>
/// <param name="Tier">The reviewer's tier, or <c>null</c> when it gave none.</param>
public sealed record HunkReview(RiskTier? Tier, IReadOnlyList<string> Categories, IReadOnlyList<ProposedFinding> Findings);

/// <summary>
/// Extension point: one fresh reviewer session per call (REQ-007 AC3).
/// Implementations: <c>DemoHunkReviewer</c> (demo mode, tests), <c>CopilotHunkReviewer</c>.
/// </summary>
public interface IHunkReviewer
{
  Task<HunkReview> ReviewAsync(HunkReviewRequest request, CancellationToken ct = default);
}

/// <summary>
/// Extension point: the new version of the files a patch touches, read from a clean
/// clone of the local source mirror with the patch applied (REQ-007 AC8).
/// </summary>
public interface IPatchedFiles
{
  /// <returns>File content by repository path; empty when the patch does not apply.</returns>
  Task<IReadOnlyDictionary<string, string>> ReadAsync(string sourceRepository, string baseCommit, string patch, string directory, CancellationToken ct = default);
}

/// <summary>The categories of the reviewer's classification (REQ-007 business rule).</summary>
public static class ReviewCategories
{
  public const string BugRisk = "bug risk";
  public const string MissingTests = "missing tests";
  public const string SpecDeviation = "spec deviation";

  public static readonly IReadOnlyList<string> All = [BugRisk, MissingTests, SpecDeviation];
}
