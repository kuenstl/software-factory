using Factory.Core.Domain;
using Factory.Core.Refinement;
using Factory.Tests.Support;

namespace Factory.Tests.Refinements;

/// <summary>REQ-002 AC16-AC20: grilling rounds, decisions and open questions.</summary>
public class GrillingTests
{
  private static readonly DateTimeOffset Now = FixedTimeProvider.DefaultNow;

  private static readonly GrillQuestion[] TwoQuestions =
  [
    new("Boundaries", "Is 06:00 already day?", "Yes, 06:00 is day."),
    new("Weekends", "Does night mode apply on weekends?", "Yes, every day."),
  ];

  private static Core.Domain.Refinement AtRules()
  {
    var r = new Core.Domain.Refinement { TicketKey = "ACME-101", State = RefinementState.Grilling, Step = RefinementStep.Rules };
    r.Answers.Idea = "Night mode";
    r.Answers.Why = "Save energy";
    return r;
  }

  private static Core.Domain.Refinement WithRound(params GrillQuestion[] round)
  {
    var r = AtRules();
    RefinementConversation.Ask(r, new AgentTurn("", "", round), Now);
    return r;
  }

  [Fact]
  public void Ask_WhenTheTurnBringsARound_ShouldListNumberedQuestionsWithRecommendations()
  {
    var r = WithRound(TwoQuestions);

    Assert.Equal(2, r.Answers.Round.Count);
    Assert.Equal(1, r.Answers.Rounds);
    Assert.Contains("1. Boundaries: Is 06:00 already day?\n   Recommended: Yes, 06:00 is day.", r.Messages[^1].Text);
    Assert.Contains("2. Weekends: Does night mode apply on weekends?", r.Messages[^1].Text);
    Assert.Equal("1. yes\n2. yes", r.Suggestion);
    Assert.All(r.Answers.Round, q => Assert.Equal(RefinementStep.Rules, q.Step));
  }

  [Fact]
  public void Ask_WhenNoMoreRoundsAreAllowed_ShouldIgnoreTheRoundAndTakeTheQuestion()
  {
    var r = AtRules();
    r.Answers.Rounds = RefinementConversation.MaxRounds;

    RefinementConversation.Ask(r, new AgentTurn("Which rules?", "A rule", TwoQuestions), Now);

    Assert.Empty(r.Answers.Round);
    // The proposed rules are part of the agent's turn (REQ-002 AC23).
    Assert.Equal(("Which rules?\n\nA rule", "A rule"), (r.Messages[^1].Text, r.Suggestion));
  }

  [Fact]
  public void Ask_WhenEveryQuestionOfTheRoundIsBlank_ShouldTakeTheQuestion()
  {
    var r = AtRules();

    RefinementConversation.Ask(r, new AgentTurn("Which rules?", "", [new GrillQuestion("Empty", " ", "")]), Now);

    Assert.Empty(r.Answers.Round);
    Assert.Equal("Which rules?", r.Messages[^1].Text);
  }

  [Fact]
  public void Answer_WhenARoundIsAnsweredWithNumberedLines_ShouldRecordDecisionsAndStayOnTheStep()
  {
    var r = WithRound(TwoQuestions);

    var outcome = RefinementConversation.Answer(r, "1. yes\n2) no, only on weekdays", Now);

    Assert.True(outcome.Accepted);
    Assert.Equal(RefinementStep.Rules, r.Step);
    Assert.Empty(r.Answers.Round);
    Assert.Equal(["Yes, 06:00 is day.", "no, only on weekdays"], r.Answers.Clarifications.Select(c => c.Answer));
  }

  [Fact]
  public void Answer_WhenAQuestionIsLeftOut_ShouldKeepItAsAnOpenQuestion()
  {
    var r = WithRound(TwoQuestions);

    RefinementConversation.Answer(r, "2. Yes.", Now);

    Assert.True(r.Answers.Clarifications[0].IsOpen);
    Assert.Equal("Yes, every day.", r.Answers.Clarifications[1].Answer);
  }

  [Fact]
  public void Answer_WhenTheRoundHasOneQuestion_ShouldTakeTheWholeReplyAsItsAnswer()
  {
    var r = WithRound(TwoQuestions[0]);

    RefinementConversation.Answer(r, "22:00 counts as night", Now);

    Assert.Equal("22:00 counts as night", Assert.Single(r.Answers.Clarifications).Answer);
  }

  [Theory]
  [InlineData("maybe later")]
  [InlineData("3. yes")]
  [InlineData("1.")]
  [InlineData("1. yes\n3. no")]
  [InlineData("2:00 should still be night")]
  public void Answer_WhenTheReplyAnswersNoQuestionOfTheRound_ShouldRefuseAndKeepTheRound(string reply)
  {
    var r = WithRound(TwoQuestions);

    var outcome = RefinementConversation.Answer(r, reply, Now);

    Assert.False(outcome.Accepted);
    Assert.Equal(RefinementConversation.RoundHint, r.Messages[^1].Text);
    Assert.Equal(2, r.Answers.Round.Count);
    Assert.Empty(r.Answers.Clarifications);
  }

  [Fact]
  public void MoveOn_WhenARoundIsOpen_ShouldKeepItsQuestionsOpenAndStopGrillingTheStep()
  {
    var r = WithRound(TwoQuestions);

    var outcome = RefinementConversation.MoveOn(r, Now);

    Assert.True(outcome.Accepted);
    Assert.All(r.Answers.Clarifications, c => Assert.True(c.IsOpen));
    Assert.Equal(2, r.Answers.Clarifications.Count);
    Assert.Empty(r.Answers.Round);
    Assert.False(RefinementConversation.MayGrill(r));
    Assert.Equal("Move on; keep the 2 questions open.", r.Messages[^1].Text);
  }

  [Fact]
  public void MoveOn_WhenNoRoundIsOpen_ShouldRefuse() =>
    Assert.False(RefinementConversation.MoveOn(AtRules(), Now).Accepted);

  [Fact]
  public void MayGrill_WhenTheStepIsAnswered_ShouldAllowRoundsAgainInTheNextStep()
  {
    var r = AtRules();
    r.Answers.Rounds = RefinementConversation.MaxRounds;

    RefinementConversation.Answer(r, "One rule: The thermostat shall keep the target", Now);

    Assert.Equal(RefinementStep.Examples, r.Step);
    Assert.True(RefinementConversation.MayGrill(r));
  }

  [Fact]
  public void Ask_WhenGrillingExamples_ShouldTieTheQuestionsToTheRule()
  {
    var r = AtRules();
    RefinementConversation.Answer(r, "Lowered at night: While it is night, the thermostat shall lower the target", Now);

    RefinementConversation.Ask(r, new AgentTurn("", "", TwoQuestions), Now);

    Assert.All(r.Answers.Round, q => Assert.Equal("Lowered at night", q.Rule));
  }

  [Fact]
  public void Build_WhenGrillingLeftDecisionsAndOpenQuestions_ShouldListBothInTheSpec()
  {
    var r = Drafted(open: true);

    Assert.Contains("## Decisions\n\n- Weekends: Yes, every day.\n", r.Spec);
    Assert.EndsWith("## Open questions\n\n- Boundaries: Is 06:00 already day? (recommended: Yes, 06:00 is day.)\n", r.Spec);
    Assert.False(RefinementDraft.DefinitionOfReady(r).Single(c => c.Label == "Every open question is answered").Met);
  }

  [Fact]
  public void Build_WhenNothingWasAsked_ShouldSayNoneInBothSections()
  {
    var r = Drafted(open: false, asked: false);

    Assert.EndsWith("## Decisions\n\n- None.\n\n## Open questions\n\n- None.\n", r.Spec);
  }

  [Fact]
  public void Build_WhenAnExampleQuestionIsDecided_ShouldAddItToTheRulesSubTask()
  {
    var r = Drafted(open: false, asked: false);
    r.Answers.Clarifications = [new Clarification { Step = RefinementStep.Examples, Rule = "Lowered at night", Title = "Boundary", Question = "06:00?", Answer = "Day" }];

    RefinementDraft.Build(r, DemoSpecs.TicketOf("ACME-101"));

    Assert.Contains("- Decided: Boundary: Day", r.SubTasks[0].Description);
    Assert.Contains("- Boundary (Lowered at night): Day", r.Spec);
  }

  [Fact]
  public void ResolveOpenQuestion_WhenAnswered_ShouldMoveItToTheDecisionsAndKeepTheEditedSpec()
  {
    var r = Drafted(open: true);
    r.Spec = r.Spec.Replace("Save energy", "Residents save energy");

    RefinementDraft.ResolveOpenQuestion(r, 0, "  No, 06:00 is still night ");

    Assert.Contains("Residents save energy", r.Spec);
    Assert.Contains("- Boundaries: No, 06:00 is still night\n- Weekends: Yes, every day.", r.Spec);
    Assert.EndsWith("## Open questions\n\n- None.\n", r.Spec);
    Assert.True(RefinementDraft.DefinitionOfReady(r).Single(c => c.Label == "Every open question is answered").Met);
  }

  [Fact]
  public void ResolveOpenQuestion_WhenTheHeadingWasDeleted_ShouldAppendTheSections()
  {
    var r = Drafted(open: true);
    r.Spec = "# My own spec\n";

    RefinementDraft.ResolveOpenQuestion(r, 0, "Yes");

    Assert.StartsWith("# My own spec\n\n## Decisions\n", r.Spec);
  }

  [Theory]
  [InlineData(-1, "Yes")]
  [InlineData(2, "Yes")]
  [InlineData(0, " ")]
  public void ResolveOpenQuestion_WhenTheIndexOrAnswerIsInvalid_ShouldThrow(int index, string answer) =>
    Assert.ThrowsAny<ArgumentException>(() => RefinementDraft.ResolveOpenQuestion(Drafted(open: true), index, answer));

  [Fact]
  public void Answer_WhenAOneQuestionRoundIsAnsweredWithATime_ShouldTakeTheWholeReply()
  {
    var r = WithRound(TwoQuestions[0]);

    RefinementConversation.Answer(r, "2:00 should still be night", Now);

    Assert.Equal("2:00 should still be night", Assert.Single(r.Answers.Clarifications).Answer);
  }

  [Fact]
  public void Ask_WhenAnIgnoredRoundComesWithoutAQuestion_ShouldAskForTheStep()
  {
    var r = AtRules();
    r.Answers.Rounds = RefinementConversation.MaxRounds;

    RefinementConversation.Ask(r, new AgentTurn(" ", "", TwoQuestions), Now);

    Assert.StartsWith("These are the rules I propose", r.Messages[^1].Text);
  }

  [Fact]
  public void ResolveOpenQuestion_WhenARuleNameContainsTheHeading_ShouldKeepTheRules()
  {
    var r = Drafted(open: true);
    r.Answers.Rules[0].Name = "## Decisions are logged";
    RefinementDraft.Build(r, DemoSpecs.TicketOf("ACME-101"));

    RefinementDraft.ResolveOpenQuestion(r, 0, "Yes");

    Assert.Contains("### Rule 1: ## Decisions are logged\n\nWhile it is night", r.Spec);
    Assert.Contains("## Out of scope", r.Spec);
  }

  [Fact]
  public void ResolveOpenQuestion_WhenTheQuestionIsAboutARule_ShouldAddTheDecisionToItsSubTask()
  {
    var r = Drafted(open: true);
    r.Answers.Clarifications[0].Rule = "Lowered at night";

    RefinementDraft.ResolveOpenQuestion(r, 0, "Yes");

    Assert.EndsWith("- Decided: Boundaries: Yes", r.SubTasks[0].Description);
  }

  // ADR-k2d5: up to two alternatives, each with its consequence, only where the decision is a trade-off.
  private static readonly GrillQuestion WeekendsWithAlternatives = new(
    "Weekends", "Does night mode apply on weekends?", "Yes, every day.",
    [new GrillAlternative("Only on weekdays", "Weekend nights stay warm.")]);

  [Fact]
  public void Ask_WhenAQuestionHasAlternatives_ShouldListEachWithItsConsequence()
  {
    var r = WithRound(WeekendsWithAlternatives);

    var alternative = Assert.Single(r.Answers.Round.Single().Alternatives);
    Assert.Equal(("Only on weekdays", "Weekend nights stay warm."), (alternative.Answer, alternative.Consequence));
    Assert.Contains("   Recommended: Yes, every day.\n   Or: Only on weekdays — Weekend nights stay warm.", r.Messages[^1].Text);
    Assert.Equal("1. yes", r.Suggestion);
  }

  [Fact]
  public void Ask_WhenTheAgentOffersTooManyOrRepeatedAlternatives_ShouldKeepTwoDistinctOnes()
  {
    var r = WithRound(new GrillQuestion("Range", "Reject a target out of range?", "Yes, reject it.",
    [
      new("yes, reject it", "Same as the recommendation."),
      new("", "No answer."),
      new("Clamp it", "The nearest valid target is\nset."),
      new("clamp it.", "A repeat."),
      new("Log it and continue", "Nothing changes for the user."),
      new("Ignore it", "A third one."),
    ]));

    var kept = r.Answers.Round.Single().Alternatives;
    Assert.Equal(RefinementConversation.MaxAlternatives, kept.Count);
    Assert.Equal(["Clamp it", "Log it and continue"], kept.Select(a => a.Answer));
    Assert.Equal("The nearest valid target is set.", kept[0].Consequence);
  }

  [Theory]
  [InlineData("1. Only on weekdays")]
  [InlineData("1. only on weekdays.")]
  public void Answer_WhenAReplyPicksAnAlternative_ShouldRecordTheAlternative(string reply)
  {
    var r = WithRound(WeekendsWithAlternatives, TwoQuestions[0]);

    RefinementConversation.Answer(r, reply + "\n2. yes", Now);

    Assert.Equal(["Only on weekdays", "Yes, 06:00 is day."], r.Answers.Clarifications.Select(c => c.Answer));
    Assert.Single(r.Answers.Clarifications[0].Alternatives);
  }

  [Fact]
  public void Build_WhenAnAlternativeWasPicked_ShouldSayWhatItWasChosenOver()
  {
    var r = Drafted(open: false);
    r.Answers.Clarifications[1].Alternatives = [new ClarificationAlternative { Answer = "Only on weekdays", Consequence = "Weekend nights stay warm." }];
    r.Answers.Clarifications[1].Answer = "Only on weekdays";

    RefinementDraft.Build(r, DemoSpecs.TicketOf("ACME-101"));

    Assert.Contains("- Weekends: Only on weekdays (instead of: Yes, every day.)\n", r.Spec);
    Assert.Contains("- Boundaries: Yes, 06:00 is day.\n", r.Spec);
  }

  [Fact]
  public void Build_WhenAQuestionWithAlternativesIsOpen_ShouldListThemAfterTheRecommendation()
  {
    var r = Drafted(open: true);
    r.Answers.Clarifications[0].Alternatives = [new ClarificationAlternative { Answer = "No, 06:00 is night", Consequence = "Night ends at 06:59." }];

    RefinementDraft.Build(r, DemoSpecs.TicketOf("ACME-101"));

    Assert.EndsWith("- Boundaries: Is 06:00 already day? (recommended: Yes, 06:00 is day.; or: No, 06:00 is night (Night ends at 06:59.))\n", r.Spec);
  }

  private static Core.Domain.Refinement Drafted(bool open, bool asked = true)
  {
    var r = AtRules();
    r.Answers.Rules = [new RuleAnswer { Name = "Lowered at night", Requirement = "While it is night, the thermostat shall lower the target", Examples = ["Given 20 °C, when it is 23:00, then 17 °C"] }];
    r.ImpactFiles = ["src/Acme.Thermostat/Thermostat.cs"];
    if (asked)
    {
      r.Answers.Clarifications =
      [
        new Clarification { Step = RefinementStep.Rules, Title = "Boundaries", Question = "Is 06:00 already day?", Recommendation = "Yes, 06:00 is day.", Answer = open ? "" : "Yes, 06:00 is day." },
        new Clarification { Step = RefinementStep.Rules, Title = "Weekends", Question = "Does night mode apply on weekends?", Recommendation = "Yes, every day.", Answer = "Yes, every day." },
      ];
    }

    RefinementDraft.Build(r, DemoSpecs.TicketOf("ACME-101"));
    return r;
  }
}
