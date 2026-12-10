using Factory.Core.Domain;
using Factory.Core.Execution;
using Factory.Core.Runs;

namespace Factory.Tests.Runs;

public class MorningReportTests
{
  private static readonly DateOnly Night = new(2026, 11, 19);

  private static Run Run(int id, string version, RunStatus status, int passed, int total, long tokens = 100, string? group = "ab-ACME-101-1") => new()
  {
    Id = id,
    TicketKey = "ACME-101",
    PromptVersion = version,
    Status = status,
    Night = Night,
    ExperimentGroup = group,
    Result = new RunResult { ScenariosPassed = passed, ScenariosTotal = total, TokenUsage = [new() { Source = "spec", Tokens = tokens }] },
  };

  [Fact]
  public void Build_WhenTwoVersionsSucceeded_ShouldNameTheHigherScoreBetter()
  {
    var report = MorningReport.Build(Night, [Run(1, "v1", RunStatus.Succeeded, 2, 3, tokens: 10), Run(2, "v2", RunStatus.Succeeded, 3, 3)]);

    Assert.Equal("v2", Assert.Single(report.Experiments).Better!.Run.PromptVersion);
  }

  [Fact]
  public void Build_WhenScoresAreEqual_ShouldNameTheCheaperBetter() =>
    Assert.Equal("v1", MorningReport.Build(Night, [Run(1, "v1", RunStatus.Succeeded, 3, 3, tokens: 10), Run(2, "v2", RunStatus.Succeeded, 3, 3)]).Experiments[0].Better!.Run.PromptVersion);

  [Fact]
  public void Build_WhenNoRunSucceeded_ShouldNameNoWinner() =>
    Assert.Null(MorningReport.Build(Night, [Run(1, "v1", RunStatus.Rejected, 0, 0), Run(2, "v2", RunStatus.Failed, 0, 0)]).Experiments[0].Better);

  [Fact]
  public void Build_WhenARunIsOfAnotherNight_ShouldLeaveItOut()
  {
    var other = Run(1, "v1", RunStatus.Succeeded, 3, 3, group: null);
    other.Night = Night.AddDays(-1);

    Assert.Empty(MorningReport.Build(Night, [other]).Rows);
  }

  [Theory]
  [InlineData("Which test project should the new tests go in?", "AGENTS.md or a skill")]
  [InlineData("What should happen when the target is exactly 30 °C?", "the spec")]
  [InlineData("I was told to keep the change small but not how small.", "the prompt")]
  public void TargetOf_WhenGivenAnOpenQuestion_ShouldPointAtWhatToImprove(string question, string target) =>
    Assert.Equal(target, MorningReport.TargetOf(question));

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

  [Fact]
  public void Build_WhenAReportLevelRunHasOpenQuestions_ShouldListThemAsFindingsNotSuggestions()
  {
    // REQ-025 AC4: a scan's items are candidates for tickets, not advice for the prompt or spec.
    var scan = Run(1, "v1", RunStatus.Succeeded, 0, 0);
    scan.RunType = "tech-debt-scan";
    scan.Result!.OpenQuestions = ["src/A.cs: duplicated loop"];
    var implement = Run(2, "v2", RunStatus.Succeeded, 3, 3);
    implement.Result!.OpenQuestions = ["Which file holds the schedule?"];

    var report = MorningReport.Build(Night, [scan, implement], new HashSet<string> { "tech-debt-scan" });

    Assert.Equal(new Finding(scan.TicketKey, 1, "tech-debt-scan", "src/A.cs: duplicated loop"), Assert.Single(report.FindingsOrEmpty));
    Assert.Equal(2, Assert.Single(report.Suggestions).RunId);
  }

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
    Assert.Equal(expected, MorningReport.StopReason(status, execution));

  [Fact]
  public void Build_WhenTokenBudgetsAreGiven_ShouldGiveEachRowTheBudgetOfItsRunType()
  {
    var run = Run(1, "v1", RunStatus.Succeeded, 3, 3);
    run.RunType = "implement-ticket";

    var row = Assert.Single(MorningReport.Build(Night, [run], tokenBudgets: new Dictionary<string, int?> { ["implement-ticket"] = 400_000 }).Rows);

    Assert.Equal(400_000, row.TokenBudget);
  }

  [Fact]
  public void Build_WhenTheRunTypeHasNoBudget_ShouldLeaveTheBudgetEmpty()
  {
    var run = Run(1, "v1", RunStatus.Succeeded, 3, 3);
    run.RunType = "unknown";

    Assert.Null(Assert.Single(MorningReport.Build(Night, [run], tokenBudgets: new Dictionary<string, int?>()).Rows).TokenBudget);
  }
}
