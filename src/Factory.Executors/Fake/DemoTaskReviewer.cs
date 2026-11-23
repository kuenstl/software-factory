using Factory.Core.Domain;
using Factory.Core.Review;
using Factory.Core.TaskLoop;

namespace Factory.Executors.Fake;

/// <summary>
/// The task reviewer of demo mode (REQ-017 AC11). It runs the thermostat checks of the
/// <see cref="DemoHunkReviewer"/> on every hunk of the task's diff against the task's brief:
/// a night end earlier than an example and an example without a test make the task not
/// spec compliant, rated important. Uses only what a task reviewer session gets.
/// </summary>
public sealed class DemoTaskReviewer : ITaskReviewer
{
  public const long CannedTokens = 600;

  private readonly DemoHunkReviewer _checks = new();

  public async Task<TaskReview> ReviewAsync(TaskReviewRequest request, CancellationToken ct = default)
  {
    var findings = new List<TaskFinding>();
    foreach (var hunk in DiffHunks.Parse(request.Diff))
    {
      // Pass 2 of the hunk checks has no optional remarks: a task review reports what blocks the task.
      var review = await _checks.ReviewAsync(new HunkReviewRequest(2, request.Instructions, hunk.FilePath, hunk.Text, "", request.Task.Brief, request.AcceptanceCriteria), ct);
      findings.AddRange(review.Findings.Select(f => new TaskFinding(Severity(f), hunk.FilePath, f.Line, f.Reason)));
    }

    var compliant = findings.All(f => f.Severity == TaskFindingSeverity.Minor);
    return new TaskReview(compliant, findings, CannedTokens);
  }

  // A spec example without a test is missing work in a task review, not a remark.
  private static TaskFindingSeverity Severity(ProposedFinding finding) =>
    finding.Severity == FindingSeverity.Critical ? TaskFindingSeverity.Critical
    : finding.Severity == FindingSeverity.Major || finding.Category is ReviewCategories.MissingTests or ReviewCategories.SpecDeviation ? TaskFindingSeverity.Important
    : TaskFindingSeverity.Minor;
}
