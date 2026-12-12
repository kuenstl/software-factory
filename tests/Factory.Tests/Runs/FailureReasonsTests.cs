using Factory.Core.Domain;
using Factory.Core.Execution;
using Factory.Core.Runs;

namespace Factory.Tests.Runs;

/// <summary>REQ-006 AC10: a failed run says why in its summary.</summary>
public class FailureReasonsTests
{
  private static ExecutionResult Result(ExecutionStatus status, string patch = "", int passed = 0, int failed = 0) =>
    new(status, patch, new TestResults("dotnet test", passed, failed, 0, ""), new RunReport("", [], []), [], [], TimeSpan.Zero);

  [Fact]
  public void Of_WhenTheTestCommandFailed_ShouldNameItWithItsCounts()
  {
    Assert.Equal("The test command `dotnet test` failed: 2 failed, 5 passed.", FailureReasons.Of(Result(ExecutionStatus.Failed, "diff", 5, 2)));
  }

  [Fact]
  public void Of_WhenTheAgentChangedNothing_ShouldSaySo()
  {
    Assert.Equal("The agent changed no file.", FailureReasons.Of(Result(ExecutionStatus.Failed, " \n")));
  }

  [Theory]
  [InlineData(ExecutionStatus.Succeeded)]
  [InlineData(ExecutionStatus.TimedOut)]
  [InlineData(ExecutionStatus.BudgetExceeded)]
  [InlineData(ExecutionStatus.Blocked)]
  public void Of_WhenTheStatusSaysItAlready_ShouldAddNothing(ExecutionStatus status)
  {
    Assert.Null(FailureReasons.Of(Result(status)));
  }

  [Fact]
  public void Of_WhenAFailedRunHasAPatchAndPassingTests_ShouldLeaveItToTheExecutorsSummary()
  {
    Assert.Null(FailureReasons.Of(Result(ExecutionStatus.Failed, "diff", passed: 3)));
  }

  [Fact]
  public void Tests_WhenThereIsNoCommand_ShouldStillSayTheTestsFailed()
  {
    Assert.Equal("The test command failed on a clean checkout: 1 failed, 0 passed.", FailureReasons.Tests(new TestResults(" ", 0, 1, 0, ""), " on a clean checkout"));
  }

  [Theory]
  [InlineData("Done.", "The agent changed no file.", "Done. The agent changed no file.")]
  [InlineData("", "The agent changed no file.", "The agent changed no file.")]
  [InlineData("Done. The agent changed no file.", "The agent changed no file.", "Done. The agent changed no file.")]
  [InlineData("Done.", null, "Done.")]
  public void Append_WhenGivenAReason_ShouldAddItOnce(string summary, string? reason, string expected)
  {
    Assert.Equal(expected, FailureReasons.Append(summary, reason));
  }

  [Fact]
  public void TailOf_WhenTheOutputIsLong_ShouldKeepItsEnd()
  {
    var output = new string('a', 10) + new string('b', RunResult.MaxTestOutput);

    var tail = RunResult.TailOf(output);

    Assert.Equal("…" + new string('b', RunResult.MaxTestOutput), tail);
  }

  [Fact]
  public void TailOf_WhenThereIsNoOutput_ShouldBeEmpty()
  {
    Assert.Equal("", RunResult.TailOf(null));
  }
}
