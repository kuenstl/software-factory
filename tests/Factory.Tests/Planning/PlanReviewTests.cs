using Factory.Core.Configuration;
using Factory.Core.Domain;
using Factory.Core.Planning;

namespace Factory.Tests.Planning;

/// <summary>REQ-034 AC3, AC4, AC9: the five checks of the plan review, the risk of a task and plan.md.</summary>
public class PlanReviewTests
{
  private static readonly string[] Rules = ["The target is lowered at night", "The set target applies by day"];

  private static readonly RiskZone[] Zones =
  [
    new(["src/**/*Heating*.cs"], ZoneTier.High, "boiler"),
    new(["src/**/*.cs"], ZoneTier.Medium, "production"),
    new(["tests/**"], ZoneTier.Low, "tests"),
  ];

  private static PlanTask Task(int[] rules, string[]? files = null, string check = "A test passes", TaskSize size = TaskSize.S) =>
    new() { Title = "Do it", Files = [.. files ?? ["src/A.cs"]], Rules = [.. rules], Check = check, Size = size };

  private static ImplementationPlan Plan(params PlanTask[] tasks) => new()
  {
    TicketKey = "ACME-101",
    Tasks = [.. tasks],
    Risks = "Off by one at 06:00.",
    Rollback = "Revert the pull request.",
    OutOfScope = "Holiday mode.",
  };

  private static PlanCheck Check(ImplementationPlan plan, int number) => PlanReview.Checks(plan, Rules).Single(c => c.Number == number);

  [Fact]
  public void Checks_WhenThePlanIsComplete_ShouldMeetAllFiveInTheirOrder()
  {
    var checks = PlanReview.Checks(Plan(Task([1]), Task([2])), Rules);

    Assert.Equal([1, 2, 3, 4, 5], checks.Select(c => c.Number));
    Assert.Equal(PlanReview.ScenariosCheck, checks[0].Label);
    Assert.All(checks, c => Assert.True(c.Met, string.Join("; ", c.Problems)));
    Assert.True(PlanReview.Passes(Plan(Task([1]), Task([2])), Rules));
  }

  [Fact]
  public void Checks_WhenARuleHasNoTask_ShouldFailCheckOneNamingTheRule() =>
    Assert.Equal(["Rule 2 \"The set target applies by day\" has no task"], Check(Plan(Task([1])), 1).Problems);

  [Fact]
  public void Checks_WhenThePlanHasNoTask_ShouldFailCheckOne() =>
    Assert.Contains("The plan has no task", Check(Plan(), 1).Problems);

  [Fact]
  public void Checks_WhenATaskNamesARuleTheSpecDoesNotHave_ShouldFailCheckOne() =>
    Assert.Equal(["Task 2 names rule 3, which the spec does not have"], Check(Plan(Task([1]), Task([2, 3])), 1).Problems);

  [Fact]
  public void Checks_WhenATaskNamesNoFileOrAnAbsolutePath_ShouldFailCheckTwo()
  {
    var problems = Check(Plan(Task([1], files: []), Task([2], files: ["/etc/passwd", "../x.cs"])), 2).Problems;

    Assert.Equal(["Task 1 names no file", "Task 2: \"/etc/passwd\" is not a relative repository path", "Task 2: \"../x.cs\" is not a relative repository path"], problems);
  }

  [Fact]
  public void Checks_WhenATaskIsLarge_ShouldFailCheckThree() =>
    Assert.Equal(["Task 2 is size L: split it"], Check(Plan(Task([1], size: TaskSize.M), Task([2], size: TaskSize.L)), 3).Problems);

  [Fact]
  public void Checks_WhenATaskHasNoCheck_ShouldFailCheckFour() =>
    Assert.Equal(["Task 1 has no test or check"], Check(Plan(Task([1], check: "  "), Task([2])), 4).Problems);

  [Fact]
  public void Checks_WhenRiskRollbackOrOutOfScopeIsMissing_ShouldFailCheckFive()
  {
    var plan = Plan(Task([1]), Task([2]));
    plan.Risks = "";
    plan.Rollback = " ";
    plan.OutOfScope = "";

    Assert.Equal(["Risk is not written down", "Rollback is not written down", "Out of scope is not written down"], Check(plan, 5).Problems);
  }

  [Fact]
  public void Checks_WhenOpenQuestionsAreLeft_ShouldFailCheckFiveAndAskForAnswersOnThePlan()
  {
    var plan = Plan(Task([1]), Task([2]));
    plan.OpenQuestions = ["Is 06:00 night?", "Which room?"];

    Assert.Equal(["2 open questions are left: answer them on the plan"], Check(plan, 5).Problems);
    Assert.False(PlanReview.Passes(plan, Rules));
  }

  [Fact]
  public void Checks_WhenEveryOpenQuestionIsAnswered_ShouldMeetCheckFive()
  {
    var plan = Plan(Task([1]), Task([2]));
    plan.Decisions = [new PlanDecision { Question = "Is 06:00 night?", Answer = "No, day starts at 06:00.", AnsweredBy = "alice" }];

    Assert.True(PlanReview.Passes(plan, Rules));
  }

  [Theory]
  [InlineData(@"src\Acme\Thermostat.cs", null, "src/Acme/Thermostat.cs")]
  [InlineData("./src/Acme/Thermostat.cs", null, "src/Acme/Thermostat.cs")]
  [InlineData(@".\src\Thermostat.cs", null, "src/Thermostat.cs")]
  [InlineData(" `src/Thermostat.cs` ", null, "src/Thermostat.cs")]
  [InlineData(@"C:\Work\repo\src\Thermostat.cs", @"C:\Work\repo", "src/Thermostat.cs")]
  [InlineData(@"c:/work/repo/src/Thermostat.cs", @"C:\Work\repo\", "src/Thermostat.cs")]
  [InlineData("/home/dev/repo/src/Thermostat.cs", "/home/dev/repo", "src/Thermostat.cs")]
  [InlineData(@"D:\other\Thermostat.cs", @"C:\Work\repo", "D:/other/Thermostat.cs")]
  [InlineData("/home/dev/repository-two/x.cs", "/home/dev/repo", "/home/dev/repository-two/x.cs")]
  public void RepositoryPath_WhenAWindowsOrAbsolutePathIsGiven_ShouldBeTheRepositoryRelativePath(string file, string? repository, string expected) =>
    Assert.Equal(expected, PlanReview.RepositoryPath(file, repository));

  [Fact]
  public void Checks_WhenAWindowsPathIsTidied_ShouldMeetCheckTwo()
  {
    var plan = Plan(PlanReview.Tidy(Task([1], [@"src\Acme\Thermostat.cs"])), Task([2]));

    Assert.Equal(["src/Acme/Thermostat.cs"], plan.Tasks[0].Files);
    Assert.True(Check(plan, 2).Met);
  }

  [Fact]
  public void Checks_WhenAPathOutsideTheRepositoryStaysAbsolute_ShouldFailCheckTwo() =>
    Assert.Equal(["Task 1: \"D:/other/x.cs\" is not a relative repository path"], Check(Plan(Task([1], ["D:/other/x.cs"]), Task([2])), 2).Problems);

  [Theory]
  [InlineData(new[] { "src/Acme/HeatingSchedule.cs", "src/Acme/A.cs" }, RiskTier.High)]
  [InlineData(new[] { "tests/ATests.cs", "src/Acme/A.cs" }, RiskTier.Medium)]
  [InlineData(new[] { "tests/ATests.cs" }, RiskTier.Low)]
  [InlineData(new[] { "README" }, RiskTier.Low)]
  public void RiskOf_WhenFilesFallIntoZones_ShouldBeTheHighestTier(string[] files, RiskTier expected) =>
    Assert.Equal(expected, PlanReview.RiskOf(Task([1], files), Zones));

  [Theory]
  [InlineData(new[] { "src/Acme/A.cs", "src/Acme/HeatingSchedule.cs", "src/Acme/HeatingPump.cs" }, "src/Acme/HeatingSchedule.cs", "boiler")]
  [InlineData(new[] { "tests/ATests.cs", "src/Acme/A.cs", "src/Acme/B.cs" }, "src/Acme/A.cs", "production")]
  [InlineData(new[] { "README", "tests/ATests.cs" }, "tests/ATests.cs", "tests")]
  public void RiskSourceOf_WhenFilesFallIntoZones_ShouldBeTheFirstFileOfTheHighestTier(string[] files, string file, string reason)
  {
    var source = PlanReview.RiskSourceOf(Task([1], files), Zones);

    Assert.Equal((file, reason), (source?.File, source?.Zone.Reason));
  }

  [Fact]
  public void RiskSourceOf_WhenNoFileIsInAZone_ShouldBeNull() =>
    Assert.Null(PlanReview.RiskSourceOf(Task([1], ["README", "docs.txt"]), Zones));

  [Fact]
  public void Markdown_WhenThePlanIsApproved_ShouldListEveryTaskWithItsRulesFilesCheckSizeAndRisk()
  {
    var plan = Plan(Task([1], ["src/Thermostat.cs"], "ThermostatTests pass", TaskSize.M), Task([2, 9], ["tests/T.cs"]));
    plan.ApprovedBy = "alice";

    var text = PlanReview.Markdown(plan, Rules, Zones);

    Assert.StartsWith("# Plan ACME-101\n\nApproved by alice.", text);
    Assert.Contains("## Task 1: Do it\n\n- Size: M, risk: medium\n- Rules: Rule 1: The target is lowered at night\n- Files: `src/Thermostat.cs`\n- Check: ThermostatTests pass\n", text);
    Assert.Contains("- Rules: Rule 2: The set target applies by day; Rule 9\n", text);
    Assert.Contains("## Risk\n\nOff by one at 06:00.\n", text);
    Assert.Contains("## Rollback\n\nRevert the pull request.\n", text);
    Assert.EndsWith("## Out of scope\n\nHoliday mode.\n", text);
  }

  [Fact]
  public void Markdown_WhenOpenQuestionsWereAnswered_ShouldListTheDecisionsLast()
  {
    var plan = Plan(Task([1]), Task([2]));
    plan.Decisions = [new PlanDecision { Question = "Is 06:00 night?", Answer = "No.", AnsweredBy = "alice" }];

    Assert.EndsWith("## Decisions\n\n- Is 06:00 night?\n  Answer: No.\n", PlanReview.Markdown(plan, Rules, Zones));
  }

  [Fact]
  public void Tidy_WhenATaskHasBlanksAndDuplicates_ShouldTrimThem()
  {
    var tidy = PlanReview.Tidy(new PlanTask { Title = " T ", Files = ["a.cs", " ", "a.cs ", "b.cs"], Rules = [2, 1, 2], Check = " c ", Size = TaskSize.M });

    Assert.Equal(("T", "a.cs b.cs", "1 2", "c", TaskSize.M), (tidy.Title, string.Join(' ', tidy.Files), string.Join(' ', tidy.Rules), tidy.Check, tidy.Size));
  }

  [Fact]
  public void Tidy_WhenAPersonWritesAnAbsoluteWindowsPathInsideTheRepository_ShouldMakeItRelative()
  {
    // REQ-034 AC4.2: a person's edit goes through Tidy with the repository, as the agent's paths do.
    var tidy = PlanReview.Tidy(Task([1], [@"C:\repo\src\Foo.cs", @"c:\Repo\src\Foo.cs", @"D:\other\Bar.cs"]), @"C:\repo");

    Assert.Equal(["src/Foo.cs", "D:/other/Bar.cs"], tidy.Files);
  }

  [Fact]
  public void Files_WhenTasksShareFiles_ShouldListEachOnceInTaskOrder()
  {
    var plan = new ImplementationPlan
    {
      Tasks = [Task([1], ["src/B.cs", " src/A.cs "]), Task([2], ["src/A.cs", "", "tests/ATests.cs"])],
    };

    Assert.Equal(["src/B.cs", "src/A.cs", "tests/ATests.cs"], PlanReview.Files(plan));
  }
}
