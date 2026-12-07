using Factory.Core.TaskLoop;

namespace Factory.Tests.TaskLoop;

/// <summary>REQ-026 AC5–AC7: when a fix round starts, what the cap decides, and the ledger lines.</summary>
public class TaskLoopRulesTests
{
  private static readonly TaskFinding Minor = new(TaskFindingSeverity.Minor, "a.cs", 3, "name");
  private static readonly TaskFinding Important = new(TaskFindingSeverity.Important, "a.cs", 4, "no test for 05:59");
  private static readonly TaskFinding Critical = new(TaskFindingSeverity.Critical, "a.cs", null, "wrong sign");

  [Theory]
  [InlineData(true, false)]
  [InlineData(false, true)]
  public void NeedsFix_WhenOnlyMinorFindings_ShouldDependOnTheSpecVerdict(bool compliant, bool expected) =>
    Assert.Equal(expected, TaskLoopRules.NeedsFix(new TaskReview(compliant, [Minor], 0)));

  [Fact]
  public void NeedsFix_WhenAnImportantFindingIsOpen_ShouldBeTrueEvenIfCompliant() =>
    Assert.True(TaskLoopRules.NeedsFix(new TaskReview(true, [Important], 0)));

  [Fact]
  public void Outcome_WhenACriticalFindingIsOpen_ShouldFail() =>
    Assert.Equal(TaskOutcome.Failed, TaskLoopRules.Outcome(new TaskReview(true, [Critical, Important], 0)));

  [Fact]
  public void Outcome_WhenNotSpecCompliant_ShouldFail() =>
    Assert.Equal(TaskOutcome.Failed, TaskLoopRules.Outcome(new TaskReview(false, [], 0)));

  [Fact]
  public void Outcome_WhenOnlyImportantFindingsAreOpen_ShouldPark() =>
    Assert.Equal(TaskOutcome.Parked, TaskLoopRules.Outcome(new TaskReview(true, [Important, Minor], 0)));

  [Fact]
  public void Outcome_WhenOnlyMinorFindings_ShouldBeClean() =>
    Assert.Equal(TaskOutcome.Clean, TaskLoopRules.Outcome(new TaskReview(true, [Minor], 0)));

  [Fact]
  public void ReviewLine_WhenFindingsOfEverySeverity_ShouldCountThemMostSevereFirst() =>
    Assert.Equal("Task 2: review: not spec compliant, 1 critical, 1 important, 1 minor",
      TaskLoopRules.ReviewLine(2, new TaskReview(false, [Minor, Important, Critical], 0)));

  [Fact]
  public void FixRoundLine_WhenTheReReviewIsClean_ShouldCountEveryFindingAddressed() =>
    Assert.Equal("Task 1: fix round 1/2 (2 addressed, 0 open)",
      TaskLoopRules.FixRoundLine(1, 1, 2, [Important, Important], new TaskReview(true, [], 0)));

  [Fact]
  public void FixRoundLine_WhenOnlyTheVerdictIsStillNegative_ShouldCountOneOpenPoint() =>
    Assert.Equal("Task 1: fix round 2/2 (0 addressed, 1 open)",
      TaskLoopRules.FixRoundLine(1, 2, 2, [Important], new TaskReview(false, [Minor], 0)));

  [Fact]
  public void FailedQuestion_WhenFindingsAreOpen_ShouldNameTheTaskTheRoundsAndTheFindings() =>
    Assert.Equal("Task 3 did not pass its review after 2 fix rounds: critical: a.cs: wrong sign",
      TaskLoopRules.FailedQuestion(3, 2, new TaskReview(true, [Critical, Minor], 0)));

  [Fact]
  public void CompleteLine_WhenFindingsWereParked_ShouldSaySo()
  {
    Assert.Equal("Task 1: complete (review clean)", TaskLoopRules.CompleteLine(1, 0));
    Assert.Equal("Task 1: complete (2 parked)", TaskLoopRules.CompleteLine(1, 2));
  }

  [Fact]
  public void FixRoundLine_WhenTheReReviewRaisesNewFindings_ShouldCountThemApartFromTheAddressedOnes() =>
    Assert.Equal("Task 1: fix round 1/2 (1 addressed, 2 open, 1 new)",
      TaskLoopRules.FixRoundLine(1, 1, 2, [Important, Critical], new TaskReview(true, [Critical, new TaskFinding(TaskFindingSeverity.Important, "b.cs", 9, "The fix broke the day rule.")], 0)));

  [Fact]
  public void IsReviewFailure_WhenGivenTheCapQuestion_ShouldRecogniseItAndNothingElse()
  {
    Assert.True(TaskLoopRules.IsReviewFailure(TaskLoopRules.FailedQuestion(1, 0, new TaskReview(false, [], 0))));
    Assert.False(TaskLoopRules.IsReviewFailure(TaskLoopRules.ParkedQuestion(1, Important)));
  }
}
