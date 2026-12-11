using Factory.Core.Domain;
using Factory.Core.Refinement;
using Factory.Tests.Support;

namespace Factory.Tests.Refinements;

/// <summary>REQ-002 AC3, AC7, AC8, AC12: the conversation state machine.</summary>
public class RefinementConversationTests
{
  private static readonly DateTimeOffset Now = FixedTimeProvider.DefaultNow;

  private static Core.Domain.Refinement New() => new() { TicketKey = "ACME-101", State = RefinementState.Grilling, Step = RefinementStep.Idea };

  private static Core.Domain.Refinement AnsweredUpTo(RefinementStep step)
  {
    var r = New();
    var answers = new Dictionary<RefinementStep, string[]>
    {
      [RefinementStep.Idea] = ["Night mode"],
      [RefinementStep.Why] = ["Residents save energy"],
      [RefinementStep.Rules] = ["Lowered at night: While it is night, the thermostat shall lower the target\nSet target by day: While it is day, the thermostat shall use the set target"],
      [RefinementStep.Examples] = ["Given 20 °C, when it is 23:00, then 17 °C", "Given 20 °C, when it is 12:00, then 20 °C"],
    };
    foreach (var (s, texts) in answers)
    {
      if (s >= step)
      {
        break;
      }

      if (s == RefinementStep.Plan)
      {
        continue; // no longer asked (ADR-0048)
      }

      foreach (var text in texts)
      {
        Assert.True(RefinementConversation.Answer(r, text, Now).Accepted);
      }
    }

    if (step == RefinementStep.Plan)
    {
      // No longer asked (ADR-0048): only a refinement saved before stands at the plan step.
      r.Step = RefinementStep.Plan;
    }

    return r;
  }

  [Theory]
  [InlineData(RefinementStep.Idea, RefinementStep.Why)]
  [InlineData(RefinementStep.Why, RefinementStep.Rules)]
  [InlineData(RefinementStep.Rules, RefinementStep.Examples)]
  [InlineData(RefinementStep.Plan, RefinementStep.Done)]
  public void Answer_WhenAccepted_ShouldMoveToTheNextStep(RefinementStep from, RefinementStep to)
  {
    var r = AnsweredUpTo(from);

    RefinementConversation.Answer(r, from == RefinementStep.Rules ? "One: The thermostat shall save\nTwo: When asked, the thermostat shall report" : from == RefinementStep.Plan ? "src/A.cs" : "text", Now);

    Assert.Equal(to, r.Step);
  }

  [Fact]
  public void Answer_WhenRulesAreGiven_ShouldAskForExamplesOfEachRuleInTurn()
  {
    var r = AnsweredUpTo(RefinementStep.Examples);

    Assert.Equal("Lowered at night", RefinementConversation.CurrentRule(r));
    RefinementConversation.Answer(r, "Given 20 °C, when it is 23:00, then 17 °C", Now);
    Assert.Equal(("Set target by day", RefinementStep.Examples), (RefinementConversation.CurrentRule(r), r.Step));
    RefinementConversation.Answer(r, "Given 20 °C, when it is 12:00, then 20 °C", Now);
    Assert.Equal(RefinementStep.Done, r.Step);
  }

  [Fact]
  public void Answer_WhenTheLastRuleHasItsExamples_ShouldFinishWithoutAskingForFiles()
  {
    var r = AnsweredUpTo(RefinementStep.Examples);

    RefinementConversation.Answer(r, "Given 20 °C, when it is 23:00, then 17 °C", Now);
    RefinementConversation.Answer(r, "Given 20 °C, when it is 12:00, then 20 °C", Now);

    Assert.Equal(RefinementStep.Done, r.Step);
    Assert.Empty(r.ImpactFiles);
  }

  [Fact]
  public void Answer_WhenSeveralExamplesAreGivenOnePerLine_ShouldKeepThemAll()
  {
    var r = AnsweredUpTo(RefinementStep.Examples);

    RefinementConversation.Answer(r, "- Given a, when b, then c\n- Given d, when e, then f", Now);

    Assert.Equal(["Given a, when b, then c", "Given d, when e, then f"], r.Answers.Rules[0].Examples);
  }

  [Fact]
  public void Answer_WhenRulesAreInEars_ShouldKeepNameAndRequirement()
  {
    var r = AnsweredUpTo(RefinementStep.Examples);

    Assert.Equal(
      [("Lowered at night", "While it is night, the thermostat shall lower the target"), ("Set target by day", "While it is day, the thermostat shall use the set target")],
      r.Answers.Rules.Select(rule => (rule.Name, rule.Requirement)));
  }

  [Theory]
  [InlineData("Lowered at night")]
  [InlineData("Lowered at night: the target goes down")]
  [InlineData("While it is night, the thermostat shall lower the target")]
  public void Answer_WhenARuleIsNotEars_ShouldRefuseWithTheHintAndStayOnTheRules(string line)
  {
    var r = AnsweredUpTo(RefinementStep.Rules);

    var outcome = RefinementConversation.Answer(r, "Set target by day: While it is day, the thermostat shall use the set target\n" + line, Now);

    Assert.Equal((false, EarsRequirement.Hint, RefinementStep.Rules, 0), (outcome.Accepted, outcome.Problem, r.Step, r.Answers.Rules.Count));
    Assert.Contains($"\"{line}\" is not an EARS rule yet", r.Messages[^1].Text);
  }

  [Fact]
  public void Answer_WhenAnExampleDoesNotParse_ShouldRefuseWithTheHintAndStayOnTheRule()
  {
    var r = AnsweredUpTo(RefinementStep.Examples);

    var outcome = RefinementConversation.Answer(r, "it should reject 40 degrees", Now);

    Assert.Equal((false, GherkinExamples.ExampleHint, RefinementStep.Examples, "Lowered at night"), (outcome.Accepted, outcome.Problem, r.Step, RefinementConversation.CurrentRule(r)));
    Assert.Contains(GherkinExamples.ExampleHint, r.Messages[^1].Text);
  }

  [Fact]
  public void Answer_WhenEmpty_ShouldRefuseAndStay()
  {
    var r = New();

    Assert.Equal((false, RefinementStep.Idea), (RefinementConversation.Answer(r, "  ", Now).Accepted, r.Step));
  }

  [Theory]
  [InlineData("../secrets.txt")]
  [InlineData("/etc/passwd")]
  [InlineData("src\\A.cs")]
  public void Answer_WhenAnImpactFileIsNotARepositoryPath_ShouldRefuse(string path)
  {
    var r = AnsweredUpTo(RefinementStep.Plan);

    Assert.False(RefinementConversation.Answer(r, path, Now).Accepted);
  }

  [Fact]
  public void Answer_WhenAccepted_ShouldRecordTheUsersMessage()
  {
    var r = New();

    RefinementConversation.Answer(r, "Night mode", Now);

    Assert.Equal((ChatAuthor.User, "Night mode"), (r.Messages.Single().From, r.Messages.Single().Text));
  }

  [Fact]
  public void Restart_WhenNotApproved_ShouldForgetEverything()
  {
    var r = AnsweredUpTo(RefinementStep.Done);

    RefinementConversation.Restart(r);

    Assert.Equal((RefinementStep.Idea, RefinementState.Grilling, 0, 0), (r.Step, r.State, r.Answers.Rules.Count, r.Messages.Count));
  }

  [Fact]
  public void SendBack_WhenADraftIsSentBack_ShouldReturnToTheRulesAndKeepTheIdeaAndTheReason()
  {
    var r = AnsweredUpTo(RefinementStep.Done);
    r.State = RefinementState.Drafted;
    r.Spec = "spec";

    RefinementConversation.SendBack(r, "  A holiday rule is missing. ", Now);

    Assert.Equal((RefinementStep.Rules, RefinementState.Grilling, "Night mode", 0, ""), (r.Step, r.State, r.Answers.Idea, r.Answers.Rules.Count, r.Spec));
    Assert.Equal(["A holiday rule is missing."], r.Answers.SentBack);
    Assert.Equal("Sent the draft back: A holiday rule is missing.", r.Messages[^1].Text);
  }

  [Fact]
  public void SendBack_WhenNotADraft_ShouldRefuse() =>
    Assert.Throws<InvalidOperationException>(() => RefinementConversation.SendBack(AnsweredUpTo(RefinementStep.Rules), "why", Now));

  [Fact]
  public void Restart_WhenSentBackBefore_ShouldForgetTheReasons()
  {
    var r = AnsweredUpTo(RefinementStep.Done);
    r.State = RefinementState.Drafted;
    RefinementConversation.SendBack(r, "why", Now);

    RefinementConversation.Restart(r);

    Assert.Empty(r.Answers.SentBack);
  }

  [Fact]
  public void Restart_WhenApproved_ShouldRefuse()
  {
    var r = New();
    r.State = RefinementState.Approved;

    Assert.Throws<InvalidOperationException>(() => RefinementConversation.Restart(r));
  }

  [Fact]
  public void Answer_WhenApproved_ShouldRefuse()
  {
    var r = AnsweredUpTo(RefinementStep.Done);

    Assert.False(RefinementConversation.Answer(r, "more", Now).Accepted);
  }
}
