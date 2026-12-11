using Factory.Core.Domain;
using Factory.Core.Execution;
using Factory.Core.Runs;

namespace Factory.Tests.Runs;

public class RunListTests
{
  private static Run Run(int id, RunStatus status = RunStatus.Succeeded, string runType = "implement-ticket") => new()
  {
    Id = id,
    TicketKey = "ACME-101",
    RunType = runType,
    PromptVersion = "v1",
    Status = status,
    Result = status is RunStatus.Planned or RunStatus.Running ? null : new RunResult { TokenUsage = [new() { Source = "spec", Tokens = 100 }] },
  };

  [Fact]
  public void Build_WhenRunsAreGiven_ShouldListThemNewestFirst() =>
    Assert.Equal([3, 2, 1], RunList.Build([Run(1), Run(3), Run(2)]).Rows.Select(r => r.Run.Id));

  [Fact]
  public void Build_WhenThereAreMoreRunsThanTheLimit_ShouldKeepTheNewest()
  {
    var rows = RunList.Build(Enumerable.Range(1, RunList.Latest + 5).Select(id => Run(id))).Rows;

    Assert.Equal(RunList.Latest, rows.Count);
    Assert.Equal(RunList.Latest + 5, rows[0].Run.Id);
    Assert.Equal(6, rows[^1].Run.Id);
  }

  [Fact]
  public void Count_WhenRunsHaveSeveralStates_ShouldCountEachStateApart()
  {
    var report = RunList.Build([Run(1), Run(2, RunStatus.Planned), Run(3, RunStatus.Running), Run(4)]);

    Assert.Equal((2, 1, 1, 0), (report.Count(RunStatus.Succeeded), report.Count(RunStatus.Planned), report.Count(RunStatus.Running), report.Count(RunStatus.Failed)));
  }

  [Fact]
  public void Row_WhenTheRunHasAResult_ShouldSumItsTokens() => Assert.Equal(100, RunList.Row(Run(1)).Tokens);

  [Fact]
  public void Row_WhenTheRunHasAPatch_ShouldCountTheAddedAndRemovedLines()
  {
    var run = Run(1);
    run.Result!.Patch = "diff --git a/a.cs b/a.cs\n--- a/a.cs\n+++ b/a.cs\n@@ -1,2 +1,2 @@\n-old\n+new\n+more\n same\n";

    Assert.Equal(3, RunList.Row(run).ChangedLines);
  }

  [Fact]
  public void Row_WhenTheRunIsPlanned_ShouldHaveNoDiffSize() => Assert.Null(RunList.Row(Run(1, RunStatus.Planned)).ChangedLines);

  [Fact]
  public void Row_WhenTheRunIsPlanned_ShouldHaveNoTokensAndNoStopReason()
  {
    var row = RunList.Row(Run(1, RunStatus.Planned));

    Assert.Null(row.Tokens);
    Assert.Null(row.StopReason);
  }

  [Theory]
  [InlineData(RunStatus.Failed, ExecutionStatus.Blocked, 0, 0, 0, FailureCategory.Spec)]
  [InlineData(RunStatus.Failed, ExecutionStatus.TimedOut, 0, 0, 0, FailureCategory.Context)]
  [InlineData(RunStatus.Failed, ExecutionStatus.Succeeded, 2, 0, 0, FailureCategory.Prompt)]
  [InlineData(RunStatus.Failed, ExecutionStatus.Failed, 0, 0, 0, FailureCategory.Infrastructure)]
  [InlineData(RunStatus.Succeeded, ExecutionStatus.Succeeded, 0, 2, 3, FailureCategory.MissingTests)]
  public void FailureCategoriesOf_WhenARunWentWrong_ShouldNameTheCause(RunStatus status, ExecutionStatus execution, int testsFailed, int passed, int total, FailureCategory expected) =>
    Assert.Equal(expected, FailureCategories.Of(status, new RunResult { Status = execution, TestsFailed = testsFailed, ScenariosPassed = passed, ScenariosTotal = total }));

  [Fact]
  public void FailureCategoriesOf_WhenEverythingPassed_ShouldBeNull() =>
    Assert.Null(FailureCategories.Of(RunStatus.Succeeded, new RunResult { Status = ExecutionStatus.Succeeded, ScenariosPassed = 3, ScenariosTotal = 3 }));

  [Theory]
  [InlineData(RunStatus.Planned, null, null)]
  [InlineData(RunStatus.Running, null, null)]
  [InlineData(RunStatus.Succeeded, ExecutionStatus.Succeeded, "finished")]
  [InlineData(RunStatus.Failed, ExecutionStatus.TimedOut, "timed out")]
  [InlineData(RunStatus.Failed, ExecutionStatus.BudgetExceeded, "over budget")]
  [InlineData(RunStatus.Failed, ExecutionStatus.Blocked, "blocked with open questions")]
  [InlineData(RunStatus.Failed, ExecutionStatus.Failed, "failed")]
  [InlineData(RunStatus.Failed, null, "failed")]
  [InlineData(RunStatus.Rejected, ExecutionStatus.Succeeded, "rejected by the patch guard")]
  [InlineData(RunStatus.Cancelled, null, "stopped")]
  public void StopReason_WhenARunEnds_ShouldNameHowItStopped(RunStatus status, ExecutionStatus? execution, string? expected) =>
    Assert.Equal(expected, RunList.StopReason(status, execution));

  [Fact]
  public void Build_WhenTokenBudgetsAreGiven_ShouldGiveEachRowTheBudgetOfItsRunType()
  {
    var row = Assert.Single(RunList.Build([Run(1)], new Dictionary<string, int?> { ["implement-ticket"] = 400_000 }).Rows);

    Assert.Equal(400_000, row.TokenBudget);
  }

  [Fact]
  public void Build_WhenTheRunTypeHasNoBudget_ShouldLeaveTheBudgetEmpty() =>
    Assert.Null(Assert.Single(RunList.Build([Run(1, runType: "unknown")], new Dictionary<string, int?>()).Rows).TokenBudget);
}
