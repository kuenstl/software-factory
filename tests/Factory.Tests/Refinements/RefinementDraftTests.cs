using Factory.Core.Domain;
using Factory.Core.Refinement;
using Factory.Tests.Support;

namespace Factory.Tests.Refinements;

/// <summary>REQ-002 AC2, AC5, AC9, AC10, the Definition of Ready, and REQ-038 (EARS, visible and hidden feature files).</summary>
public class RefinementDraftTests
{
  private const string Night = "Given 20 °C, when it is 23:00, then 17 °C";
  private const string Dawn = "Given 20 °C, when it is 05:59, then 17 °C";
  private const string Day = "Given 20 °C, when it is 12:00, then 20 °C";

  private static Core.Domain.Refinement Drafted()
  {
    var r = new Core.Domain.Refinement
    {
      TicketKey = "ACME-101",
      Answers = new RefinementAnswers
      {
        Idea = "Night mode",
        Why = "Residents save energy at night.",
        Rules =
        [
          new RuleAnswer { Name = "The target is lowered at night", Requirement = "While it is night, the thermostat shall lower the target by 3 °C", Examples = [Night, Dawn] },
          new RuleAnswer { Name = "The set target applies by day", Requirement = "While it is day, the thermostat shall use the set target", Examples = [Day] },
        ],
      },
      ImpactFiles = ["src/Acme.Thermostat/Thermostat.cs"],
    };
    RefinementDraft.Build(r, DemoSpecs.TicketOf("ACME-101"));
    // Checked against today's code, where every hidden scenario fails (ADR-k99k).
    r.ScenarioCheck = new ScenarioCheck
    {
      Commit = "abc",
      ScenariosHash = ScenarioChecks.Hash(r.HiddenScenarios),
      Outcomes = r.HiddenScenarios.Select(h => new ScenarioCheckOutcome { Feature = h.FileName, Ran = true }).ToList(),
    };
    return r;
  }

  [Fact]
  public void Build_WhenAnswersAreComplete_ShouldMakeAVisibleFeatureAndOneSubTaskPerRule()
  {
    var r = Drafted();

    Assert.Equal(["acme-101-the-target-is-lowered-at-night.feature", "acme-101-the-set-target-applies-by-day.feature"], r.VisibleScenarios.Select(h => h.FileName));
    Assert.Equal(
      ["The target is lowered at night: While it is night, the thermostat shall lower the target by 3 °C", "The set target applies by day: While it is day, the thermostat shall use the set target"],
      r.SubTasks.Select(t => t.Summary));
    Assert.Equal(RefinementState.Drafted, r.State);
  }

  [Theory]
  [InlineData("Boost period", "", "Boost period")]
  [InlineData("Boost period", "When boost is pressed, the thermostat shall heat for 30 minutes.", "Boost period: When boost is pressed, the thermostat shall heat for 30 minutes")]
  public void SubTaskSummary_WhenARuleHasANameAndASentence_ShouldSayWhatTheRuleRequires(string name, string requirement, string expected)
  {
    Assert.Equal(expected, RefinementDraft.SubTaskSummary(new RuleAnswer { Name = name, Requirement = requirement }));
  }

  [Fact]
  public void SubTaskSummary_WhenTheSentenceIsLong_ShouldCutItAtAWordWithAnEllipsis()
  {
    var rule = new RuleAnswer { Name = "Boost period", Requirement = "When boost is pressed " + string.Join(' ', Enumerable.Repeat("and the room is cold", 20)) + ", the thermostat shall heat" };

    var summary = RefinementDraft.SubTaskSummary(rule);

    Assert.True(summary.Length <= RefinementDraft.MaxSubTaskSummary, summary);
    Assert.StartsWith("Boost period: When boost is pressed and the room", summary);
    Assert.EndsWith("…", summary);
    Assert.DoesNotContain(" …", summary);
  }

  [Fact]
  public void Build_WhenARuleHasTwoExamples_ShouldHideTheLastInAHiddenFileOfTheSameName()
  {
    var r = Drafted();

    Assert.Equal([[1], []], r.Answers.Rules.Select(rule => rule.Hidden));
    var hidden = Assert.Single(r.HiddenScenarios);
    Assert.Equal("acme-101-the-target-is-lowered-at-night.feature", hidden.FileName);
    Assert.Contains("When it is 05:59", hidden.Content);
    Assert.DoesNotContain("When it is 23:00", hidden.Content);
    Assert.Contains("When it is 23:00", r.VisibleScenarios[0].Content);
    Assert.DoesNotContain("05:59", r.VisibleScenarios[0].Content);
  }

  [Fact]
  public void Build_WhenHiddenScenariosAreOff_ShouldKeepEveryExampleVisible()
  {
    var r = Drafted();

    RefinementDraft.Build(r, DemoSpecs.TicketOf("ACME-101"), hide: false);

    Assert.Equal([[], []], r.Answers.Rules.Select(rule => rule.Hidden));
    Assert.Empty(r.HiddenScenarios);
    Assert.Contains("When it is 23:00", r.VisibleScenarios[0].Content);
    Assert.Contains("When it is 05:59", r.VisibleScenarios[0].Content);
  }

  [Fact]
  public void Scenarios_WhenHiddenScenariosAreOff_ShouldIgnoreTheHiddenMarks()
  {
    var r = Drafted();

    var (visible, hidden) = RefinementDraft.Scenarios(DemoSpecs.TicketOf("ACME-101"), r.Answers, hide: false);

    Assert.Empty(hidden);
    Assert.Contains("When it is 05:59", visible[0].Content);
  }

  [Fact]
  public void SetHidden_WhenHiddenScenariosAreOff_ShouldRefuseToHide()
  {
    var r = Drafted();

    var refused = Assert.Throws<InvalidOperationException>(() => RefinementDraft.SetHidden(r, DemoSpecs.TicketOf("ACME-101"), 0, 0, true, hide: false));

    Assert.Equal(RefinementDraft.HiddenOff, refused.Message);
  }

  [Fact]
  public void ShowAll_WhenADraftHasHiddenExamples_ShouldLeaveNoHiddenScenario()
  {
    var r = Drafted();

    RefinementDraft.ShowAll(r, DemoSpecs.TicketOf("ACME-101"));

    Assert.Empty(r.HiddenScenarios);
    Assert.All(r.Answers.Rules, rule => Assert.Empty(rule.Hidden));
    Assert.Contains("When it is 05:59", r.VisibleScenarios[0].Content);
  }

  [Fact]
  public void DefinitionOfReady_WhenHiddenScenariosAreOff_ShouldNotAskForTheCheckAgainstTodaysCode()
  {
    var r = Drafted();
    r.ScenarioCheck = null;
    r.Answers.Rules[1].Hidden = [0];

    var checks = RefinementDraft.DefinitionOfReady(r, hide: false);

    Assert.DoesNotContain(checks, c => ScenarioChecks.Labels.Contains(c.Label));
    Assert.All(checks, c => Assert.True(c.Met, c.Label));
    Assert.Contains(RefinementDraft.DefinitionOfReady(r), c => c.Label == ScenarioChecks.Checked && !c.Met);
  }

  [Fact]
  public void Build_WhenARuleIsInEars_ShouldStateItInItsFeatureFiles()
  {
    var r = Drafted();

    Assert.Contains("  EARS (state-driven): While it is night, the thermostat shall lower the target by 3 °C\n", r.VisibleScenarios[0].Content);
    Assert.Contains("  EARS (state-driven): While it is night", r.HiddenScenarios[0].Content);
  }

  [Fact]
  public void Build_WhenAnswersAreComplete_ShouldWriteTheSpecWithEveryRuleButNoExample()
  {
    var spec = Drafted().Spec;

    Assert.StartsWith("# Spec: ACME-101 — Night mode lowers the target temperature\n", spec);
    Assert.Contains(
      "### Rule 2: The set target applies by day\n\nWhile it is day, the thermostat shall use the set target\n\n- Pattern: state-driven\n- Scenarios: `features/acme-101-the-set-target-applies-by-day.feature`\n",
      spec);
    Assert.DoesNotContain("Given", spec);
  }

  [Fact]
  public void Build_WhenAnswersAreComplete_ShouldNameTheRuleAndItsFileInTheSubTaskButNoExample()
  {
    var subTask = Drafted().SubTasks[0];

    Assert.Equal("- Rule: While it is night, the thermostat shall lower the target by 3 °C\n- Scenarios: features/acme-101-the-target-is-lowered-at-night.feature", subTask.Description);
  }

  [Fact]
  public void SetHidden_WhenAnExampleIsHiddenOrShown_ShouldRebuildTheFeatureFilesOnly()
  {
    var r = Drafted();
    r.Spec = "edited";

    RefinementDraft.SetHidden(r, DemoSpecs.TicketOf("ACME-101"), 0, 1, false);

    Assert.Empty(r.HiddenScenarios);
    Assert.Contains("05:59", r.VisibleScenarios[0].Content);

    RefinementDraft.SetHidden(r, DemoSpecs.TicketOf("ACME-101"), 0, 0, true);

    Assert.Equal([0], r.Answers.Rules[0].Hidden);
    Assert.Contains("23:00", Assert.Single(r.HiddenScenarios).Content);
    Assert.DoesNotContain("23:00", r.VisibleScenarios[0].Content);
    Assert.Equal("edited", r.Spec);
  }

  [Theory]
  [InlineData(2, 0)]
  [InlineData(0, 2)]
  [InlineData(-1, 0)]
  public void SetHidden_WhenTheExampleDoesNotExist_ShouldThrow(int rule, int example)
  {
    Assert.Throws<ArgumentOutOfRangeException>(() => RefinementDraft.SetHidden(Drafted(), DemoSpecs.TicketOf("ACME-101"), rule, example, true));
  }

  [Fact]
  public void DefinitionOfReady_WhenComplete_ShouldMeetEveryCheck()
  {
    Assert.All(RefinementDraft.DefinitionOfReady(Drafted()), c => Assert.True(c.Met, c.Label));
  }

  [Fact]
  public void DefinitionOfReady_WhenTheDraftHasNoImpactFiles_ShouldStillBeMet()
  {
    var r = Drafted();
    r.ImpactFiles = [];

    Assert.All(RefinementDraft.DefinitionOfReady(r), c => Assert.True(c.Met, c.Label));
  }

  [Theory]
  [InlineData("Why it matters is written")]
  [InlineData("At least one rule")]
  [InlineData("Every rule has an example")]
  [InlineData("Every open question is answered")]
  [InlineData("Every rule is written in EARS")]
  [InlineData("Every rule keeps a visible example")]
  public void DefinitionOfReady_WhenAPartIsMissing_ShouldFailThatCheck(string label)
  {
    var r = Drafted();
    switch (label)
    {
      case "Why it matters is written": r.Answers.Why = " "; break;
      case "At least one rule": r.Answers.Rules = []; break;
      case "Every rule has an example": r.Answers.Rules[1].Examples = []; break;
      case "Every rule is written in EARS": r.Answers.Rules[1].Requirement = ""; break;
      case "Every rule keeps a visible example": r.Answers.Rules[1].Hidden = [0]; break;
      default: r.Answers.Clarifications = [new Clarification { Title = "Weekends", Question = "Weekends too?" }]; break;
    }

    Assert.False(RefinementDraft.DefinitionOfReady(r).Single(c => c.Label == label).Met);
  }

  [Fact]
  public void JiraComment_WhenBuilt_ShouldHoldTheSpecAndVisibleScenariosButNoHiddenScenarioNorSubTasks()
  {
    var r = Drafted();

    var comment = RefinementDraft.JiraComment(r, "demo.developer");

    // REQ-002 AC10 (ADR-d6mj): sub-tasks follow with the plan.
    Assert.Contains(RefinementDraft.SubTasksFollow, comment);
    Assert.DoesNotContain("Sub-tasks:", comment);
    Assert.Contains("### Rule 1", comment);
    Assert.Contains("features/acme-101-the-target-is-lowered-at-night.feature:\n{code}\n@ACME-101\nFeature:", comment);
    Assert.Contains("When it is 23:00", comment);
    Assert.DoesNotContain("05:59", comment);
    Assert.Contains("Hidden acceptance scenarios: 1, kept in the orchestrator.", comment);
  }

  [Fact]
  public void JiraComment_WhenTheTicketIsAGitHubIssue_ShouldWriteTheFeatureFilesAsMarkdownCodeBlocks()
  {
    // REQ-039 AC9: GitHub renders Markdown, not Jira's {code} blocks.
    var comment = RefinementDraft.JiraComment(Drafted(), "demo.developer", markdown: true);

    Assert.Contains("features/acme-101-the-target-is-lowered-at-night.feature:\n```gherkin\n@ACME-101\nFeature:", comment);
    Assert.DoesNotContain("{code}", comment);
  }
}
