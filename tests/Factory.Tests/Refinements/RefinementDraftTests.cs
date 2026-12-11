using Factory.Core.Domain;
using Factory.Core.Refinement;
using Factory.Tests.Support;

namespace Factory.Tests.Refinements;

/// <summary>REQ-002 AC2, AC5, AC9, AC10 and the Definition of Ready.</summary>
public class RefinementDraftTests
{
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
          new RuleAnswer { Name = "The target is lowered at night", Examples = ["Given 20 °C, when it is 23:00, then 17 °C"] },
          new RuleAnswer { Name = "The set target applies by day", Examples = ["Given 20 °C, when it is 12:00, then 20 °C"] },
        ],
      },
      ImpactFiles = ["src/Acme.Thermostat/Thermostat.cs"],
    };
    RefinementDraft.Build(r, DemoSpecs.TicketOf("ACME-101"));
    return r;
  }

  [Fact]
  public void Build_WhenAnswersAreComplete_ShouldMakeOneHiddenFeatureAndOneSubTaskPerRule()
  {
    var r = Drafted();

    Assert.Equal(["acme-101-the-target-is-lowered-at-night.feature", "acme-101-the-set-target-applies-by-day.feature"], r.HiddenScenarios.Select(h => h.FileName));
    Assert.Equal(["The target is lowered at night", "The set target applies by day"], r.SubTasks.Select(t => t.Summary));
    Assert.Equal(RefinementState.Drafted, r.State);
  }

  [Fact]
  public void Build_WhenAnswersAreComplete_ShouldWriteTheSpecWithEveryRuleAndExample()
  {
    var spec = Drafted().Spec;

    Assert.StartsWith("# Spec: ACME-101 — Night mode lowers the target temperature\n", spec);
    Assert.Contains("### Rule 2: The set target applies by day\n\n- Given 20 °C, when it is 12:00, then 20 °C\n", spec);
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
  public void DefinitionOfReady_WhenAPartIsMissing_ShouldFailThatCheck(string label)
  {
    var r = Drafted();
    switch (label)
    {
      case "Why it matters is written": r.Answers.Why = " "; break;
      case "At least one rule": r.Answers.Rules = []; break;
      case "Every rule has an example": r.Answers.Rules[1].Examples = []; break;
      default: r.Answers.Clarifications = [new Clarification { Title = "Weekends", Question = "Weekends too?" }]; break;
    }

    Assert.False(RefinementDraft.DefinitionOfReady(r).Single(c => c.Label == label).Met);
  }

  [Fact]
  public void JiraComment_WhenBuilt_ShouldHoldTheSpecAndSubTasksButNoScenario()
  {
    var r = Drafted();

    var comment = RefinementDraft.JiraComment(r, ["ACME-105", "ACME-106"], "demo.developer");

    Assert.Contains("- ACME-105 The target is lowered at night", comment);
    Assert.Contains("### Rule 1", comment);
    Assert.DoesNotContain("Scenario:", comment);
    Assert.DoesNotContain("Feature:", comment);
  }
}
