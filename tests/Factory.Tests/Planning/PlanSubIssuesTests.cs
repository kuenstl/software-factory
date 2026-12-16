using Factory.Core.Configuration;
using Factory.Core.Domain;
using Factory.Core.Planning;
using Factory.Core.Refinement;
using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;

namespace Factory.Tests.Planning;

/// <summary>REQ-034 AC16 (ADR-d6mj): the sub-issues a plan's approval writes under its ticket.</summary>
public class PlanSubIssuesTests
{
  private static readonly SubIssuesConfig FromTasks = SubIssuesConfig.Default;

  private static PlanTask Task(string title, int[] rules, string[]? files = null) =>
    new() { Title = title, Files = [.. files ?? ["src/A.cs"]], Rules = [.. rules], Check = "A test passes", Size = TaskSize.M };

  private static ImplementationPlan Plan(params PlanTask[] tasks) => new() { TicketKey = "ACME-101", Tasks = [.. tasks] };

  private static Refinement Refinement() => new()
  {
    TicketKey = "ACME-101",
    Answers = new RefinementAnswers
    {
      Rules =
      [
        new RuleAnswer { Name = "Night setback", Requirement = "While it is night, the thermostat shall lower the target by 3 degrees." },
        new RuleAnswer { Name = "Day target" },
      ],
    },
    SubTasks =
    [
      new SubTask { Summary = "Night setback: While it is night, the thermostat shall lower the target by 3 degrees", Description = "- Scenarios: features/a.feature" },
      new SubTask { Summary = "Day target", Description = "- Scenarios: features/b.feature" },
    ],
  };

  [Fact]
  public void For_WhenThePlanHasEnoughTasks_ShouldGiveOnePerTaskInOrder()
  {
    var result = PlanSubIssues.For(Plan(Task("Lower the target", [1]), Task("Keep the day target", [2])), Refinement(), FromTasks);

    Assert.Null(result.Reason);
    Assert.Equal(SubIssueSource.PlanTasks, result.From);
    Assert.Equal(["Lower the target", "Keep the day target"], result.SubIssues.Select(s => s.Summary));
    Assert.All(result.SubIssues, s => Assert.Null(s.Key));
  }

  [Fact]
  public void FromTask_WhenBuilt_ShouldNameTheRulesWithTheirSentenceTheFilesTheCheckAndTheSize()
  {
    var issue = PlanSubIssues.FromTask(Task("Lower the target", [1, 2], ["src/Thermostat.cs", "tests/ThermostatTests.cs"]), Refinement().Answers.Rules);

    Assert.Equal(
      "- Rule 1: Night setback: While it is night, the thermostat shall lower the target by 3 degrees.\n"
      + "- Rule 2: Day target\n"
      + "- File: src/Thermostat.cs\n"
      + "- File: tests/ThermostatTests.cs\n"
      + "- Check: A test passes\n"
      + "- Size: M",
      issue.Description);
  }

  [Fact]
  public void FromTask_WhenARuleNumberIsNotInTheSpec_ShouldNameOnlyItsNumber()
  {
    var issue = PlanSubIssues.FromTask(Task("Lower the target", [7]), Refinement().Answers.Rules);

    Assert.StartsWith("- Rule 7\n", issue.Description);
  }

  [Fact]
  public void FromTask_WhenTheTitleIsLong_ShouldShortenItAtAWord()
  {
    var title = string.Join(' ', Enumerable.Repeat("lower", 40));

    var issue = PlanSubIssues.FromTask(Task(title, [1]), Refinement().Answers.Rules);

    Assert.True(issue.Summary.Length <= RefinementDraft.MaxSubTaskSummary);
    Assert.EndsWith("lower…", issue.Summary);
  }

  [Fact]
  public void For_WhenThePlanHasFewerTasksThanMinTasks_ShouldGiveNoneAndSayWhy()
  {
    var result = PlanSubIssues.For(Plan(Task("Lower the target", [1, 2])), Refinement(), FromTasks);

    Assert.Empty(result.SubIssues);
    Assert.Equal("The plan has 1 task, fewer than 2: a small change needs none.", result.Reason);
  }

  [Fact]
  public void For_WhenTheTeamWritesNone_ShouldGiveNone()
  {
    var result = PlanSubIssues.For(Plan(Task("A", [1]), Task("B", [2])), Refinement(), new SubIssuesConfig(SubIssueSource.None, 2));

    Assert.Empty(result.SubIssues);
    Assert.Contains("sub-issues.yaml", result.Reason);
  }

  [Fact]
  public void For_WhenTheyComeFromRules_ShouldGiveTheDraftsSubTasks()
  {
    var result = PlanSubIssues.For(Plan(Task("A", [1, 2]), Task("B", [2]), Task("C", [2])), Refinement(), new SubIssuesConfig(SubIssueSource.Rules, 2));

    Assert.Equal(Refinement().SubTasks.Select(t => (t.Summary, t.Description)), result.SubIssues.Select(s => (s.Summary, s.Description)));
  }

  [Fact]
  public void For_WhenTheSpecsApprovalAlreadyCreatedSubTasks_ShouldGiveNone()
  {
    // A refinement approved before ADR-d6mj wrote its sub-tasks then.
    var refinement = Refinement();
    refinement.SubTasks[0].JiraKey = "ACME-109";

    var result = PlanSubIssues.For(Plan(Task("A", [1]), Task("B", [2])), refinement, FromTasks);

    Assert.Empty(result.SubIssues);
    Assert.Equal("The spec's approval already created them.", result.Reason);
  }

  [Property]
  public Property For_ForAnyNumberOfTasksAndMinTasks_ShouldGiveOnePerTaskOrNoneBelowMinTasks() =>
    Prop.ForAll(Gen.Choose(0, 8).ToArbitrary(), Gen.Choose(1, 6).ToArbitrary(), (tasks, minTasks) =>
    {
      var plan = Plan([.. Enumerable.Range(1, tasks).Select(i => Task($"Task {i}", [1]))]);
      var result = PlanSubIssues.For(plan, Refinement(), new SubIssuesConfig(SubIssueSource.PlanTasks, minTasks));
      return tasks >= minTasks && tasks > 0
        ? result.SubIssues.Count == tasks && result.Reason is null
        : result.SubIssues.Count == 0 && result.Reason is not null;
    });

  // REQ-034 AC18 (ADR-v4w9): approving a withdrawn plan again.
  [Fact]
  public void Again_WhenATaskWasRenamed_ShouldKeepTheMatchWriteTheNewOneAndListTheOldOne()
  {
    var written = new List<PlanSubIssue>
    {
      new() { Summary = "Read the clock", Description = "old", Key = "ACME-110" },
      new() { Summary = "Lower the target", Description = "old", Key = "ACME-111" },
    };
    var current = PlanSubIssues.For(Plan(Task(" read the CLOCK ", [1]), Task("Show the night setback", [2])), Refinement(), FromTasks);

    var again = PlanSubIssues.Again(written, current);

    Assert.Equal(
      [("Read the clock", "ACME-110", false), ("Show the night setback", null, false), ("Lower the target", "ACME-111", true)],
      again.SubIssues.Select(s => (s.Summary, s.Key, s.NoLongerInPlan)).ToList());
    Assert.Equal("old", again.SubIssues[0].Description);
    Assert.Null(again.Reason);
  }

  [Fact]
  public void Again_WhenTheTasksAreUnchanged_ShouldWriteNothingNew()
  {
    var current = PlanSubIssues.For(Plan(Task("A", [1]), Task("B", [2])), Refinement(), FromTasks);
    var written = current.SubIssues.Select((s, i) => new PlanSubIssue { Summary = s.Summary, Description = s.Description, Key = $"ACME-{110 + i}" }).ToList();

    var again = PlanSubIssues.Again(written, current);

    Assert.Equal(["ACME-110", "ACME-111"], again.SubIssues.Select(s => s.Key));
    Assert.DoesNotContain(again.SubIssues, s => s.NoLongerInPlan);
  }

  [Fact]
  public void Again_WhenTwoTasksShareATitle_ShouldMatchEachWrittenOneOnce()
  {
    var written = new List<PlanSubIssue> { new() { Summary = "A", Key = "ACME-110" } };
    var current = PlanSubIssues.For(Plan(Task("A", [1]), Task("A", [2])), Refinement(), FromTasks);

    var again = PlanSubIssues.Again(written, current);

    Assert.Equal(["ACME-110", null], again.SubIssues.Select(s => s.Key));
  }

  [Fact]
  public void Again_WhenThePlanNowGetsNone_ShouldKeepTheReasonAndListEveryWrittenOne()
  {
    var written = new List<PlanSubIssue> { new() { Summary = "A", Key = "ACME-110" }, new() { Summary = "B" } };
    var current = PlanSubIssues.For(Plan(Task("A", [1, 2])), Refinement(), FromTasks);

    var again = PlanSubIssues.Again(written, current);

    // B was never written, so it is simply gone.
    Assert.Equal([("A", "ACME-110", true)], again.SubIssues.Select(s => (s.Summary, s.Key, s.NoLongerInPlan)).ToList());
    Assert.Contains("fewer than 2", again.Reason);
  }

  [Property]
  public Property Again_ForAnyTitles_ShouldKeepEveryWrittenKeyOnce(string[] writtenTitles, string[] taskTitles)
  {
    var written = (writtenTitles ?? []).Select((t, i) => new PlanSubIssue { Summary = t ?? "", Key = $"K-{i}" }).ToList();
    var tasks = (taskTitles ?? []).Select(t => Task(t ?? "", [1, 2])).ToArray();
    var again = PlanSubIssues.Again(written, PlanSubIssues.For(Plan(tasks), Refinement(), FromTasks));
    var keys = again.SubIssues.Where(s => s.Key is not null).Select(s => s.Key).ToList();
    return (keys.Count == written.Count && keys.Distinct().Count() == written.Count).ToProperty();
  }
}
