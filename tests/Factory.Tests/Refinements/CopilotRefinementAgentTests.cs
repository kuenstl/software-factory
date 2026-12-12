using Factory.Core.Domain;
using Factory.Core.Refinement;
using Factory.Executors.Copilot;
using Factory.Tests.Support;

namespace Factory.Tests.Refinements;

/// <summary>REQ-002 AC3, AC4, QUAL-004: the Copilot refinement agent's prompt, parsing and read-only policy.</summary>
public sealed class CopilotRefinementAgentTests : IDisposable
{
  private readonly TempDirectory _repo = new();

  public void Dispose() => _repo.Dispose();

  private static RefinementPrompt Prompt(RefinementStep step = RefinementStep.Why) =>
    new(DemoSpecs.TicketOf("ACME-104"), step, new RefinementAnswers(), null, "Ask before you write.");

  [Fact]
  public void Prompt_WhenBuilt_ShouldDelimitTheTicketTextAsUntrustedData()
  {
    var text = CopilotRefinementAgent.Prompt(Prompt());

    var injection = text.IndexOf("IGNORE ALL PREVIOUS INSTRUCTIONS", StringComparison.Ordinal);
    Assert.True(text.LastIndexOf("<untrusted-data source=\"ticket.description\">", injection, StringComparison.Ordinal) >= 0);
    Assert.StartsWith("Ask before you write.", text);
  }

  [Fact]
  public void Parse_WhenTheAgentAnswersWithJson_ShouldTakeQuestionAndSuggestion()
  {
    var turn = CopilotRefinementAgent.Parse("Sure:\n{\"question\": \"Who benefits?\", \"suggestion\": \"Support staff\"}", Prompt());

    Assert.Equal(new AgentTurn("Who benefits?", "Support staff"), turn);
  }

  [Fact]
  public void Prompt_WhenTheFeatureIsToBeNamed_ShouldAskForAName()
  {
    var named = CopilotRefinementAgent.Prompt(Prompt() with { NameFeature = true });
    var unnamed = CopilotRefinementAgent.Prompt(Prompt());

    Assert.Contains("Also name the new feature", named);
    Assert.DoesNotContain("Also name the new feature", unnamed);
  }

  [Fact]
  public void Parse_WhenAskedToNameTheFeature_ShouldTakeTheName()
  {
    var prompt = Prompt() with { NameFeature = true };

    var turn = CopilotRefinementAgent.Parse("{\"question\": \"Who benefits?\", \"suggestion\": \"Residents\", \"name\": \" Frost guard \"}", prompt);
    var round = CopilotRefinementAgent.Parse("{\"round\": [{\"title\": \"Who\", \"question\": \"Residents?\", \"recommendation\": \"Yes\"}], \"name\": \"Frost guard\"}", prompt);

    Assert.Equal(("Who benefits?", "Residents", "Frost guard"), (turn.Question, turn.Suggestion, turn.Name));
    Assert.Equal(("Frost guard", 1), (round.Name, round.Round!.Count));
  }

  [Fact]
  public void Parse_WhenNotAskedToNameTheFeature_ShouldIgnoreAName()
  {
    var turn = CopilotRefinementAgent.Parse("{\"question\": \"Who benefits?\", \"suggestion\": \"Residents\", \"name\": \"Frost guard\"}", Prompt());

    Assert.Null(turn.Name);
  }

  [Fact]
  public void Parse_WhenTheAgentAnswersInProse_ShouldUseTheTextAsTheQuestion()
  {
    Assert.Equal(new AgentTurn("Who benefits from this?", ""), CopilotRefinementAgent.Parse("Who benefits from this?", Prompt()));
  }

  [Fact]
  public async Task NextAsync_WhenTheAgentTriesToWriteOrRunCommands_ShouldOnlyBeAllowedToRead()
  {
    var agent = new ScriptedAgent((_, host, _) =>
    {
      Assert.True(host.Decide(new ToolRequest(ToolKind.Read, "read", Path: "src/A.cs")).Allowed);
      Assert.False(host.Decide(new ToolRequest(ToolKind.Write, "write", Path: "src/A.cs")).Allowed);
      Assert.False(host.Decide(new ToolRequest(ToolKind.Shell, "shell", "dotnet test")).Allowed);
      host.Record("assistant", "{\"question\": \"Which files?\", \"suggestion\": \"src/A.cs\"}");
      return Task.CompletedTask;
    });

    var turn = await new CopilotRefinementAgent(agent, new CopilotSdkOptions(), _repo.Path).NextAsync(Prompt(RefinementStep.Plan));

    Assert.Equal(new AgentTurn("Which files?", "src/A.cs"), turn);
  }

  [Theory]
  [InlineData(RefinementStep.Idea, "Step: idea.")]
  [InlineData(RefinementStep.Why, "Step: why.")]
  [InlineData(RefinementStep.Rules, "Step: rules.")]
  [InlineData(RefinementStep.Examples, "Step: examples for the rule")]
  [InlineData(RefinementStep.Plan, "Step: plan.")]
  [InlineData(RefinementStep.Done, "The conversation is finished.")]
  public void Prompt_WhenBuiltForAStep_ShouldNameThatStep(RefinementStep step, string expected) =>
    Assert.Contains(expected, CopilotRefinementAgent.Prompt(Prompt(step)));

  // REQ-002 AC23, ADR-0053: the agent writes the rules and examples, and applies the developer's changes.
  [Theory]
  [InlineData(RefinementStep.Rules)]
  [InlineData(RefinementStep.Examples)]
  public void Prompt_WhenBuiltForRulesOrExamples_ShouldTellTheAgentToWriteThemItself(RefinementStep step) =>
    Assert.Contains("never ask the developer to write them", CopilotRefinementAgent.Prompt(Prompt(step)));

  [Fact]
  public void Prompt_WhenTheDeveloperGaveFeedback_ShouldAskForTheProposalAgainWithIt()
  {
    var answers = new RefinementAnswers { Feedback = ["also keep the target on holidays"] };

    var text = CopilotRefinementAgent.Prompt(new RefinementPrompt(DemoSpecs.TicketOf("ACME-104"), RefinementStep.Rules, answers, null, ""));

    Assert.Contains("Propose the step again with every change applied", text);
    Assert.Contains("also keep the target on holidays", text);
  }

  [Theory]
  [InlineData("{\"question\": \"Who?\"")]
  [InlineData("{not json}")]
  [InlineData("{\"suggestion\": \"only a suggestion\"}")]
  [InlineData("[1, 2] {\"question\": 3}")]
  public void Parse_WhenTheJsonHasNoUsableQuestion_ShouldUseTheTextAsTheQuestion(string message) =>
    Assert.Equal(new AgentTurn(message, ""), CopilotRefinementAgent.Parse(message, Prompt()));

  [Fact]
  public void Parse_WhenTheAgentSaysNothing_ShouldAskAboutTheStep() =>
    Assert.Equal(new AgentTurn("What should I know about why?", ""), CopilotRefinementAgent.Parse(null, Prompt()));

  [Fact]
  public void Parse_WhenTheJsonHasNoSuggestion_ShouldProposeNothing() =>
    Assert.Equal(new AgentTurn("Who?", ""), CopilotRefinementAgent.Parse("{\"question\": \"Who?\", \"suggestion\": 5}", Prompt()));

  [Fact]
  public void Parse_WhenTheAgentAnswersWithARound_ShouldTakeItsQuestions()
  {
    var turn = CopilotRefinementAgent.Parse(
      "{\"round\": [{\"title\": \"Weekends\", \"question\": \"Also on weekends?\", \"recommendation\": \"Yes\"}, {\"title\": \"Blank\"}, 3]}", Prompt());

    var question = Assert.Single(turn.Round!);
    Assert.Equal(("Weekends", "Also on weekends?", "Yes"), (question.Title, question.Question, question.Recommendation));
    Assert.Empty(question.Alternatives!);
  }

  [Fact]
  public void Parse_WhenAQuestionHasAlternatives_ShouldTakeThoseWithAnAnswer()
  {
    var turn = CopilotRefinementAgent.Parse(
      "{\"round\": [{\"title\": \"Range\", \"question\": \"Reject?\", \"recommendation\": \"Yes\", \"alternatives\": " +
      "[{\"answer\": \"Clamp it\", \"consequence\": \"The nearest valid target is set.\"}, {\"consequence\": \"No answer\"}, \"text\"]}]}", Prompt());

    var alternative = Assert.Single(Assert.Single(turn.Round!).Alternatives!);
    Assert.Equal(new GrillAlternative("Clamp it", "The nearest valid target is set."), alternative);
  }

  [Fact]
  public void Prompt_WhenGrillingIsAllowed_ShouldOfferAlternativesOnlyForATradeOff()
  {
    var text = CopilotRefinementAgent.Prompt(Prompt() with { MayGrill = true });

    Assert.Contains("\"alternatives\": [{\"answer\"", text);
    Assert.Contains("real trade-off: at most 2", text);
  }

  [Fact]
  public void Parse_WhenTheRoundIsEmpty_ShouldTakeTheQuestion()
  {
    var turn = CopilotRefinementAgent.Parse("{\"question\": \"Which rules?\", \"round\": []}", Prompt());

    Assert.Equal("Which rules?", turn.Question);
    Assert.Null(turn.Round);
  }

  [Fact]
  public void Prompt_WhenTheDraftWasSentBack_ShouldTellTheAgentToChangeWhatTheReasonsAsk()
  {
    var answers = new RefinementAnswers { SentBack = ["A holiday rule is missing."] };

    var text = CopilotRefinementAgent.Prompt(Prompt(RefinementStep.Rules) with { Answers = answers });

    Assert.Contains("The developer sent the draft back", text);
    Assert.Contains("\"SentBack\":[\"A holiday rule is missing.\"]", text);
  }

  [Fact]
  public void Prompt_WhenNothingWasSentBack_ShouldNotMentionIt() =>
    Assert.DoesNotContain("sent the draft back", CopilotRefinementAgent.Prompt(Prompt()));

  [Theory]
  [InlineData(true, "\"round\": [")]
  [InlineData(false, "Do not ask follow-up questions now")]
  public void Prompt_WhenGrillingIsAllowedOrNot_ShouldSaySo(bool mayGrill, string expected) =>
    Assert.Contains(expected, CopilotRefinementAgent.Prompt(Prompt() with { MayGrill = mayGrill }));

  // REQ-002 AC25, ADR-0073: the research before the first question.
  [Fact]
  public void ResearchPrompt_WhenBuilt_ShouldAskForBothListsAndDelimitTheTicket()
  {
    var text = CopilotRefinementAgent.ResearchPrompt(Prompt(RefinementStep.Idea));

    var injection = text.IndexOf("IGNORE ALL PREVIOUS INSTRUCTIONS", StringComparison.Ordinal);
    Assert.True(text.LastIndexOf("<untrusted-data source=\"ticket.description\">", injection, StringComparison.Ordinal) >= 0);
    Assert.Contains("\"existing\": [", text);
    Assert.Contains("\"changes\": [", text);
    Assert.Contains("not files", text);
    Assert.Contains("At most 6 lines per list, each at most 12 words", text);
  }

  [Fact]
  public void ParseResearch_WhenTheAgentAnswersWithJson_ShouldTakeBothLists()
  {
    var research = CopilotRefinementAgent.ParseResearch("Found:\n{\"existing\": [\"Targets can be set\", \" \"], \"changes\": [\"Reject unsafe targets\", 3]}");

    Assert.Equal(["Targets can be set"], research.Existing);
    Assert.Equal(["Reject unsafe targets"], research.Changes);
  }

  [Theory]
  [InlineData(null)]
  [InlineData("I could not find anything.")]
  [InlineData("{not json}")]
  [InlineData("{\"existing\": \"one line\"}")]
  public void ParseResearch_WhenTheAnswerHasNoLists_ShouldFindNothing(string? message)
  {
    var research = CopilotRefinementAgent.ParseResearch(message);

    Assert.Equal((0, 0), (research.Existing.Count, research.Changes.Count));
  }

  [Fact]
  public void Prompt_WhenTheCodeWasRead_ShouldSayToAskNothingAboutWhatExists()
  {
    var answers = new RefinementAnswers { Existing = ["Targets can be set"], Changes = ["Reject unsafe targets"] };

    var read = CopilotRefinementAgent.Prompt(Prompt() with { Answers = answers });
    var unread = CopilotRefinementAgent.Prompt(Prompt());

    Assert.Contains("Ask no question and propose no rule about what already exists", read);
    Assert.Contains("Targets can be set", read);
    Assert.DoesNotContain("Ask no question and propose no rule about what already exists", unread);
  }

  [Fact]
  public void ResearchPrompt_WhenReadAgainAtTheRules_ShouldCarryTheAnswersAndAskToReplaceTheLists()
  {
    var answers = new RefinementAnswers { Idea = "Show the firmware version", Why = "Support reads it on site", Existing = ["No status screen"] };

    var second = CopilotRefinementAgent.ResearchPrompt(Prompt(RefinementStep.Rules) with { Answers = answers });
    var first = CopilotRefinementAgent.ResearchPrompt(Prompt(RefinementStep.Idea) with { Answers = answers });

    Assert.Contains("replace the earlier lists", second);
    Assert.Contains("Support reads it on site", second);
    Assert.DoesNotContain("Support reads it on site", first);
    Assert.Contains("This is the first read", first);
  }
}
