using Factory.Core.Bundles;
using Factory.Core.Execution;
using Factory.Core.TaskLoop;
using Factory.Executors.Copilot;
using Factory.Executors.Fake;
using Factory.Tests.Support;

namespace Factory.Tests.TaskLoop;

/// <summary>REQ-026 AC11: the demo task reviewer finds the thermostat deviations in a task diff.</summary>
public class DemoTaskReviewerTests
{
  private static readonly PlannedTask Night = new(1, "The target is lowered at night", "Lower the target, one test for each example:\n- when it is 23:00, then 17 °C\n- when it is 05:59, then 17 °C", []);

  [Fact]
  public async Task ReviewAsync_WhenTheNightEndsEarlyWithoutAFinalTest_ShouldFindTwoImportantDeviations()
  {
    var review = await new DemoTaskReviewer().ReviewAsync(new TaskReviewRequest("", Night, "", [], FakeExecutor.LoadTaskPatch("ACME-101", "v1", new TaskStep(1, 0))!, []));

    Assert.False(review.SpecCompliant);
    Assert.Equal(2, review.Findings.Count(f => f.Severity == TaskFindingSeverity.Important));
    Assert.Contains(review.Findings, f => f.Text.Contains("ends at 05:00", StringComparison.Ordinal));
    Assert.Contains(review.Findings, f => f.Text.Contains("No test for 05:59", StringComparison.Ordinal));
  }

  [Fact]
  public async Task ReviewAsync_WhenTheWholePatchIsReviewed_ShouldFindNothing()
  {
    var review = await new DemoTaskReviewer().ReviewAsync(new TaskReviewRequest("", Night, "", [], FakeExecutor.LoadPatch("ACME-101")!, []));

    Assert.Equal((true, 0), (review.SpecCompliant, review.Findings.Count));
  }
}
