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

    var outcome = RefinementConversation.Answer(r, "Given a target of 20 °C, it rejects 40 °C", Now);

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

  // REQ-002 AC23 (ADR-0053): the agent writes the rules and examples; the developer takes them or says what to change.
  [Theory]
  [InlineData("yes")]
  [InlineData("Looks right.")]
  [InlineData("LGTM")]
  public void Answer_WhenTheDeveloperTakesTheProposedRules_ShouldUseTheSuggestion(string reply)
  {
    var r = AnsweredUpTo(RefinementStep.Rules);
    r.Suggestion = "Lowered at night: While it is night, the thermostat shall lower the target";

    var outcome = RefinementConversation.Answer(r, reply, Now);

    Assert.Equal((true, RefinementStep.Examples), (outcome.Accepted, r.Step));
    Assert.Equal("While it is night, the thermostat shall lower the target", Assert.Single(r.Answers.Rules).Requirement);
    Assert.Equal(reply, r.Messages[^1].Text);
  }

  [Fact]
  public void Answer_WhenTheDeveloperSaysWhatToChangeInTheRules_ShouldKeepItAsFeedbackAndStayOnTheRules()
  {
    var r = AnsweredUpTo(RefinementStep.Rules);
    r.Suggestion = "Lowered at night: While it is night, the thermostat shall lower the target";

    var outcome = RefinementConversation.Answer(r, "also keep the target on holidays", Now);

    Assert.Equal((true, RefinementStep.Rules, ""), (outcome.Accepted, r.Step, r.Suggestion));
    Assert.Equal(["also keep the target on holidays"], r.Answers.Feedback);
    Assert.Empty(r.Answers.Rules);
    Assert.Equal((ChatAuthor.User, "also keep the target on holidays"), (r.Messages[^1].From, r.Messages[^1].Text));
  }

  [Fact]
  public void Answer_WhenTheDeveloperSaysWhatToChangeInTheExamples_ShouldKeepItAsFeedbackAndStayOnTheRule()
  {
    var r = AnsweredUpTo(RefinementStep.Examples);
    r.Suggestion = "Given 20 °C, when it is 23:00, then 17 °C";

    var outcome = RefinementConversation.Answer(r, "add one for midnight", Now);

    Assert.Equal((true, RefinementStep.Examples, "Lowered at night"), (outcome.Accepted, r.Step, RefinementConversation.CurrentRule(r)));
    Assert.Equal(["add one for midnight"], r.Answers.Feedback);
  }

  [Fact]
  public void Answer_WhenATakenProposalIsNotEars_ShouldSendTheHintToTheAgentInsteadOfRefusing()
  {
    var r = AnsweredUpTo(RefinementStep.Rules);
    r.Suggestion = "Lowered at night: the target goes down";

    var outcome = RefinementConversation.Answer(r, "yes", Now);

    Assert.Equal((true, RefinementStep.Rules), (outcome.Accepted, r.Step));
    Assert.Contains(EarsRequirement.Hint, Assert.Single(r.Answers.Feedback));
  }

  [Fact]
  public void Answer_WhenTheStepMovesOn_ShouldClearTheFeedback()
  {
    var r = AnsweredUpTo(RefinementStep.Rules);
    RefinementConversation.Answer(r, "also keep the target on holidays", Now);

    RefinementConversation.Answer(r, "Lowered at night: While it is night, the thermostat shall lower the target", Now);

    Assert.Equal(RefinementStep.Examples, r.Step);
    Assert.Empty(r.Answers.Feedback);
  }

  [Fact]
  public void Ask_WhenTheAgentProposesRules_ShouldShowThemInItsTurnAndAwaitConfirmation()
  {
    var r = AnsweredUpTo(RefinementStep.Rules);

    RefinementConversation.Ask(r, new AgentTurn("These are the rules I propose.", "Lowered at night: While it is night, the thermostat shall lower the target"), Now);

    Assert.Equal("These are the rules I propose.\n\nLowered at night: While it is night, the thermostat shall lower the target", r.Messages[^1].Text);
    Assert.True(RefinementConversation.AwaitsConfirmation(r));
  }

  [Fact]
  public void Ask_WhenTheAgentProposesTheIdea_ShouldLeaveTheProposalInTheAnswerBox()
  {
    var r = New();

    RefinementConversation.Ask(r, new AgentTurn("What does it change?", "Night mode"), Now);

    Assert.Equal(("What does it change?", "Night mode"), (r.Messages[^1].Text, r.Suggestion));
    Assert.False(RefinementConversation.AwaitsConfirmation(r));
  }

  // Plain feedback that uses the form's words is still feedback (REQ-002 AC23).
  [Theory]
  [InlineData(RefinementStep.Rules, "it shall also beep when locked")]
  [InlineData(RefinementStep.Examples, "Given that kids are fast, add a 10 second timeout")]
  [InlineData(RefinementStep.Examples, "Given more time I would add a midnight case")]
  public void Answer_WhenFeedbackUsesTheFormsWords_ShouldStillBeFeedback(RefinementStep step, string reply)
  {
    var r = AnsweredUpTo(step);

    var outcome = RefinementConversation.Answer(r, reply, Now);

    Assert.Equal((true, step), (outcome.Accepted, r.Step));
    Assert.Equal([reply], r.Answers.Feedback);
  }

  [Theory]
  [InlineData("the thermostat shall reject odd targets")]
  [InlineData("When the lock is on the thermostat shall ignore the buttons")]
  public void Answer_WhenARuleIsWrittenOutWithoutAName_ShouldRefuseWithTheHint(string reply)
  {
    var r = AnsweredUpTo(RefinementStep.Rules);

    var outcome = RefinementConversation.Answer(r, reply, Now);

    Assert.Equal((false, EarsRequirement.Hint), (outcome.Accepted, outcome.Problem));
    Assert.Empty(r.Answers.Feedback);
  }

  [Fact]
  public void Ask_WhenANoteComesWithARound_ShouldOpenTheRoundsTurnWithIt()
  {
    var r = AnsweredUpTo(RefinementStep.Rules);

    RefinementConversation.Ask(r, new AgentTurn("", "", [new GrillQuestion("Weekends", "Weekends too?", "Yes.")]), Now, "I added Jira ACME-104 to the context.");

    Assert.StartsWith("I added Jira ACME-104 to the context. Before I propose the rules, one question:", r.Messages[^1].Text);
  }
}
