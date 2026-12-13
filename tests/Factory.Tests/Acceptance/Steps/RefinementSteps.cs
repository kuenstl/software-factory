using Factory.Core.Audit;
using Factory.Core.Domain;
using Factory.Core.Ports;
using Factory.Core.Refinement;
using Factory.Web.Api;
using Factory.Web.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Reqnroll;

namespace Factory.Tests.Acceptance.Steps;

/// <summary>Step bindings of RefinementChat.feature (REQ-002), on the demo app's services.</summary>
[Binding]
public sealed partial class RefinementSteps(DemoContext demo)
{
  private const string User = "demo.developer";
  private Refinement? _refinement;
  private ReplyOutcome? _outcome;
  private Exception? _error;
  private int _commentsBefore;
  private string _idea = "";
  private int _decisions;

  private RefinementService Service => demo.RequireApp().Services.GetRequiredService<RefinementService>();

  private IIssueTracker Jira => demo.RequireApp().Services.GetRequiredService<IIssueTracker>();

  [Given("the source mirror does not exist yet")]
  public void GivenTheSourceMirrorDoesNotExistYet() =>
    Assert.False(Directory.Exists(Path.Combine(demo.RequireApp().DataDirectory, "mirror", ".git")));

  [Then("the source mirror exists")]
  public void ThenTheSourceMirrorExists() =>
    Assert.True(Directory.Exists(Path.Combine(demo.RequireApp().DataDirectory, "mirror", ".git")));

  private AgentActivityState? _activity;

  // AC29: the step holds the entry open while it reads it, as the request does while the page asks.
  [When(@"^I start refining (ACME-\d+) while the chat follows the agent$")]
  public async Task WhenIStartRefiningWhileTheChatFollows(string key)
  {
    var activities = demo.RequireApp().Services.GetRequiredService<AgentActivities>();
    using var followed = activities.Follow("acceptance-turn");
    _refinement = await Service.StartAsync(key, User);
    _activity = activities.Of("acceptance-turn");
  }

  [Then(@"^the chat says ""(.*)"" after (\d+) tool uses$")]
  public void ThenTheChatSays(string step, int actions) =>
    Assert.Equal((step, actions), (_activity!.Step, _activity.Actions));

  [When(@"^I start refining (ACME-\d+)$")]
  public async Task WhenIStartRefining(string key)
  {
    _commentsBefore = (await Jira.GetIssueAsync(key))!.Comments.Count;
    _refinement = await Service.StartAsync(key, User);
  }

  [When("I accept every proposal until the draft is ready")]
  public async Task WhenIAcceptEveryProposal()
  {
    while (_refinement!.Step != RefinementStep.Done)
    {
      await SendAsync(_refinement.Suggestion);
      Assert.True(_outcome!.Accepted, _outcome.Problem);
    }
  }

  [When("I accept every proposal until the examples of the first rule")]
  public async Task WhenIAcceptUntilTheFirstRulesExamples()
  {
    while (_refinement!.Step != RefinementStep.Examples)
    {
      await SendAsync(_refinement.Suggestion);
    }
  }

  [When("I answer {string}")]
  public Task WhenIAnswer(string text) => SendAsync(text.Replace("\\n", "\n"));

  [When("I accept every proposal until the rules")]
  public async Task WhenIAcceptUntilTheRules()
  {
    while (_refinement!.Step != RefinementStep.Rules)
    {
      await SendAsync(_refinement.Suggestion);
    }
  }

  [When("I move on")]
  public async Task WhenIMoveOn()
  {
    (_refinement, _outcome) = await Service.MoveOnAsync(_refinement!.Id);
    Assert.True(_outcome.Accepted, _outcome.Problem);
  }

  [When("I accept the recommendation of every open question")]
  public async Task WhenIAcceptEveryRecommendation()
  {
    var open = _refinement!.Answers.Clarifications.Select((c, i) => (c, i)).Where(x => x.c.IsOpen).ToList();
    foreach (var (question, index) in open)
    {
      _refinement = await Service.ResolveOpenQuestionAsync(_refinement.Id, index, question.Recommendation);
    }
  }

  [Then("the agent asks a round of {int} numbered questions with recommended answers")]
  public void ThenTheAgentAsksARound(int count)
  {
    Assert.Equal(count, _refinement!.Answers.Round.Count);
    var text = _refinement.Messages[^1].Text;
    for (var i = 1; i <= count; i++)
    {
      Assert.Contains($"{i}. {_refinement.Answers.Round[i - 1].Title}: ", text);
    }

    Assert.All(_refinement.Answers.Round, q => Assert.Contains("Recommended: " + q.Recommendation, text));
  }

  [Then("the question {string} offers the alternative {string} with its consequence")]
  public void ThenTheQuestionOffersTheAlternative(string title, string answer)
  {
    var alternative = Assert.Single(_refinement!.Answers.Round.Single(q => q.Title == title).Alternatives);
    Assert.Equal(answer, alternative.Answer);
    Assert.NotEmpty(alternative.Consequence);
    Assert.Contains($"   Or: {answer} — {alternative.Consequence}", _refinement.Messages[^1].Text);
  }

  [Then("the question {string} offers no alternative")]
  public void ThenTheQuestionOffersNoAlternative(string title) =>
    Assert.Empty(_refinement!.Answers.Round.Single(q => q.Title == title).Alternatives);

  [Then("the spec lists the decision {string}")]
  public void ThenTheSpecListsTheDecision(string decision)
  {
    var decisions = _refinement!.Spec[_refinement.Spec.IndexOf("## Decisions", StringComparison.Ordinal)..];
    Assert.Contains($"- {decision}\n", decisions);
  }

  [Then("the answer box proposes \"yes\" for each question")]
  public void ThenTheAnswerBoxProposesYes() =>
    Assert.Equal(string.Join('\n', _refinement!.Answers.Round.Select((_, i) => $"{i + 1}. yes")), _refinement.Suggestion);

  [Then("the decisions of the rules step are recorded")]
  public void ThenTheDecisionsAreRecorded()
  {
    var decisions = _refinement!.Answers.Clarifications.Where(c => c.Step == RefinementStep.Rules).ToList();
    Assert.Equal(2, decisions.Count);
    Assert.Equal(decisions[0].Recommendation, decisions[0].Answer);
    Assert.Equal("no, only on weekdays", decisions[1].Answer);
    Assert.Empty(_refinement.Answers.Round);
  }

  [Then("the agent proposes the rules")]
  public void ThenTheAgentProposesTheRules()
  {
    Assert.Equal(RefinementStep.Rules, _refinement!.Step);
    Assert.Contains("these are the rules I propose", _refinement.Messages[^1].Text);
    Assert.Contains("The target is lowered at night", _refinement.Suggestion);
  }

  [Then("the agent explains how to answer a round")]
  public void ThenTheAgentExplainsTheRound()
  {
    Assert.False(_outcome!.Accepted);
    Assert.Equal(RefinementConversation.RoundHint, _refinement!.Messages[^1].Text);
  }

  [Then("the round stays open")]
  public void ThenTheRoundStaysOpen()
  {
    Assert.Equal(2, _refinement!.Answers.Round.Count);
    Assert.Empty(_refinement.Answers.Clarifications);
  }

  [Then("the spec lists {int} open questions")]
  public void ThenTheSpecListsOpenQuestions(int count)
  {
    var open = _refinement!.Spec[_refinement.Spec.IndexOf("## Open questions", StringComparison.Ordinal)..];
    Assert.Equal(count, open.Split('\n').Count(l => l.StartsWith("- ", StringComparison.Ordinal) && l.Contains("(recommended: ")));
  }

  [Then("the spec lists the answers under {string}")]
  public void ThenTheSpecListsTheAnswersUnder(string heading)
  {
    var spec = _refinement!.Spec;
    var section = spec[spec.IndexOf("## " + heading, StringComparison.Ordinal)..spec.IndexOf("## Open questions", StringComparison.Ordinal)];
    Assert.All(_refinement.Answers.Clarifications, c => Assert.Contains($"- {c.Title}: {c.Answer}", section));
    Assert.EndsWith("## Open questions\n\n- None.\n", spec);
  }

  [When("I send the draft back because {string}")]
  public async Task WhenISendTheDraftBack(string reason)
  {
    _idea = _refinement!.Answers.Idea;
    _decisions = _refinement.Answers.Clarifications.Count;
    _refinement = await Service.SendBackAsync(_refinement.Id, reason, User);
  }

  [Then("the chat is back at the rules with the idea, the why and the decisions kept")]
  public void ThenTheChatIsBackAtTheRules()
  {
    Assert.Equal((RefinementState.Grilling, RefinementStep.Rules), (_refinement!.State, _refinement.Step));
    Assert.Equal(_idea, _refinement.Answers.Idea);
    Assert.NotEmpty(_refinement.Answers.Why);
    Assert.Equal(_decisions, _refinement.Answers.Clarifications.Count);
    Assert.Empty(_refinement.Answers.Rules);
    Assert.Equal("", _refinement.Spec);
  }

  [Then("the agent's question names the reason {string}")]
  public void ThenTheQuestionNamesTheReason(string reason)
  {
    Assert.Equal($"Sent the draft back: {reason}", _refinement!.Messages[^2].Text);
    Assert.Contains(reason, _refinement.Messages[^1].Text);
    Assert.Equal([reason], _refinement.Answers.SentBack);
  }

  [Then("the audit log records the send-back by {string}")]
  public async Task ThenTheAuditLogRecordsTheSendBack(string user)
  {
    var entries = await demo.RequireApp().Services.GetRequiredService<IAuditLog>().ListAsync(50);
    Assert.Contains(entries, e => e.Actor == user && e.Action == "refinement.send-back");
  }

  [Then("sending the draft back without a reason is refused")]
  public async Task ThenSendingBackWithoutAReasonIsRefused()
  {
    _error = await Record.ExceptionAsync(() => Service.SendBackAsync(_refinement!.Id, "  ", User));
    Assert.Equal(RefinementService.SendBackNeedsAReason, Assert.IsType<RefinementRefusedException>(_error).Message);
  }

  [Then("the draft is still ready to approve")]
  public async Task ThenTheDraftIsStillReady()
  {
    var stored = (await Service.FindByIdAsync(_refinement!.Id))!;
    Assert.Equal((RefinementState.Drafted, RefinementStep.Done), (stored.State, stored.Step));
    Assert.Empty(stored.Answers.SentBack);
  }

  [When("I check the draft against today's code")]
  public async Task WhenICheckAgainstTodaysCode() => _refinement = await Service.CheckScenariosAsync(_refinement!.Id, User);

  private IReadOnlyList<Task> _started = [];

  // REQ-002 AC35, ADR-mj3n: one pass of the automatic check, waiting for the checks it started.
  [When("the factory looks for drafts to check")]
  public async Task WhenTheFactoryLooksForDraftsToCheck()
  {
    var automatic = demo.RequireApp().Services.GetRequiredService<AutomaticScenarioChecks>();
    _started = await automatic.ScanAsync();
    await Task.WhenAll(_started);
    _refinement = await Service.FindByIdAsync(_refinement!.Id);
  }

  [Then("the factory starts no check")]
  public void ThenTheFactoryStartsNoCheck() => Assert.Empty(_started);

  [When("I show the hidden example of the first rule")]
  public async Task WhenIShowTheHiddenExampleOfTheFirstRule() =>
    _refinement = await Service.SetHiddenAsync(_refinement!.Id, 0, _refinement.Answers.Rules[0].Hidden[0], hidden: false);

  [When("I mark the draft as a refactoring")]
  public async Task WhenIMarkTheDraftAsARefactoring() =>
    _refinement = await Service.UpdateDraftAsync(_refinement!.Id, _refinement.Spec, _refinement.SubTasks, refactoring: true);

  [Then("the check lists the scenario of {string} as already passing and the others as failing")]
  public void ThenTheCheckLists(string rule)
  {
    var outcomes = _refinement!.ScenarioCheck!.Outcomes;
    var passing = Assert.Single(outcomes, o => o.Ran && o.Passed);
    var file = Assert.Single(_refinement.HiddenScenarios, h => h.Content.Contains(rule, StringComparison.Ordinal)).FileName;
    Assert.Contains(Path.GetFileNameWithoutExtension(file), passing.Feature, StringComparison.OrdinalIgnoreCase);
    Assert.All(outcomes.Where(o => o != passing), o => Assert.False(o.Passed, o.Scenario));
  }

  [Then("the check lists every hidden scenario as unbound")]
  public void ThenEveryScenarioIsUnbound()
  {
    var outcomes = _refinement!.ScenarioCheck!.Outcomes;
    Assert.NotEmpty(outcomes);
    Assert.All(outcomes, o => Assert.True(o.Unbound && !o.Ran, o.Scenario));
  }

  [Then("the audit log records the scenario check by {string}")]
  public async Task ThenTheAuditLogRecordsTheCheck(string user)
  {
    var entries = await demo.RequireApp().Services.GetRequiredService<IAuditLog>().ListAsync(50);
    Assert.Contains(entries, e => e.Actor == user && e.Action == "refinement.scenario-check");
  }

  [When("I approve the draft")]
  public async Task WhenIApprove() => _refinement = await Service.ApproveAsync(_refinement!.Id, User);

  [Then("the agent asks what the ticket changes and proposes an answer")]
  public void ThenTheAgentAsksFirst()
  {
    var message = Assert.Single(_refinement!.Messages);
    Assert.Equal(ChatAuthor.Agent, message.From);
    Assert.Contains("what does this ticket change?", message.Text);
    Assert.Equal("Night mode lowers the target temperature", _refinement.Suggestion);
  }

  [Then("the side column lists what is already there and what is to change")]
  public void ThenTheSideColumnListsTheResearch()
  {
    var research = RefinementDto.From(_refinement!).CodeResearch;
    Assert.Contains(research.Existing, l => l.Contains("set target", StringComparison.Ordinal));
    Assert.Contains(research.Changes, l => l.Contains("at night", StringComparison.Ordinal));
    Assert.False(research.Failed);
  }

  [Then("the code was read before the first question")]
  public void ThenTheCodeWasReadBeforeTheFirstQuestion() =>
    Assert.Equal(RefinementStep.Idea, RefinementDto.From(_refinement!).CodeResearch.ReadAt);

  [Then("the code was read again for the rules")]
  public void ThenTheCodeWasReadAgainForTheRules()
  {
    var research = RefinementDto.From(_refinement!).CodeResearch;
    Assert.Equal((RefinementStep.Rules, RefinementStep.Rules), (_refinement!.Step, research.ReadAt));
    Assert.NotEmpty(research.Existing);
    Assert.NotEmpty(research.Changes);
  }

  [Then("there is no draft yet")]
  public void ThenThereIsNoDraftYet()
  {
    Assert.Equal((RefinementState.Grilling, ""), (_refinement!.State, _refinement.Spec));
    Assert.Empty(_refinement.HiddenScenarios);
  }

  [Then("the draft has a spec, {int} visible and {int} hidden feature files and {int} sub-tasks")]
  public void ThenTheDraftHas(int visible, int hidden, int subTasks)
  {
    Assert.Equal(RefinementState.Drafted, _refinement!.State);
    Assert.StartsWith("# Spec: ACME-101", _refinement.Spec);
    Assert.Equal((visible, hidden), (_refinement.VisibleScenarios.Count, _refinement.HiddenScenarios.Count));
    Assert.Equal(subTasks, _refinement.SubTasks.Count);
  }

  [Then("no question asked for files")]
  public void ThenNoQuestionAskedForFiles()
  {
    Assert.Equal(RefinementStep.Done, _refinement!.Step);
    Assert.DoesNotContain(_refinement.Messages, m => m.From == ChatAuthor.Agent && m.Text.Contains("files", StringComparison.OrdinalIgnoreCase));
    Assert.Empty(_refinement.ImpactFiles);
  }

  [Then("the Definition of Ready does not ask for impact files")]
  public void ThenTheDefinitionOfReadyAsksForNoFiles() =>
    Assert.DoesNotContain(RefinementDraft.DefinitionOfReady(_refinement!), c => c.Label.Contains("impact", StringComparison.OrdinalIgnoreCase));

  [Then("the Definition of Ready holds")]
  public void ThenTheDefinitionOfReadyHolds() => Assert.All(RefinementDraft.DefinitionOfReady(_refinement!), c => Assert.True(c.Met, c.Label));

  [Then(@"^Jira has a comment on (ACME-\d+) with the spec that says sub-tasks follow with the plan$")]
  public async Task ThenJiraHasTheComment(string key)
  {
    var comment = (await Jira.GetIssueAsync(key))!.Comments[^1].Body;
    Assert.Contains("# Spec: ACME-101", comment);
    Assert.Contains(RefinementDraft.SubTasksFollow, comment);
  }

  [Then("the comment contains no hidden scenario")]
  public async Task ThenTheCommentHasNoScenario()
  {
    var comment = (await Jira.GetIssueAsync(_refinement!.TicketKey))!.Comments[^1].Body;
    // Visible scenarios go to Jira (REQ-038); no hidden example may, in any form.
    var hidden = _refinement.Answers.Rules.SelectMany(r => r.Hidden.Select(i => r.Examples[i])).ToList();
    Assert.NotEmpty(hidden);
    foreach (var example in hidden)
    {
      Assert.DoesNotContain(example, comment);
      var steps = GherkinExamples.ParseExample(example)!;
      Assert.DoesNotContain(string.Join("\n", steps.Skip(1).Select(s => $"    {s.Keyword} {s.Text}")), comment);
    }
  }

  [Then(@"^Jira has (\d+) sub-tasks under (ACME-\d+)$")]
  public async Task ThenJiraHasSubTasks(int count, string parent)
  {
    var issues = await Jira.ListIssuesAsync("ACME");
    Assert.Equal(count, issues.Count(i => i.ParentKey == parent && i.IssueType == "Sub-task"));
  }

  [Then("each sub-task of the draft is titled with its rule's name and what the rule requires")]
  public void ThenEachSubTaskOfTheDraftIsTitled()
  {
    var titles = _refinement!.SubTasks.Select(t => t.Summary).ToList();
    Assert.Equal(_refinement.Answers.Rules.Select(r => $"{r.Name}: {r.Requirement.TrimEnd('.')}"), titles);
    Assert.All(titles, t => Assert.Contains(" shall ", t));
  }

  [Then(@"^each sub-task under (ACME-\d+) is titled with its rule's name and what the rule requires$")]
  public async Task ThenEachSubTaskIsTitled(string parent)
  {
    var stored = await Service.FindAsync(parent);
    var titles = (await Jira.ListIssuesAsync("ACME")).Where(i => i.ParentKey == parent && i.IssueType == "Sub-task").Select(i => i.Summary).ToList();
    Assert.Equal(stored!.Answers.Rules.Select(r => $"{r.Name}: {r.Requirement.TrimEnd('.')}"), titles);
    Assert.All(titles, t => Assert.Contains(" shall ", t));
  }

  [Then("the hidden scenarios are stored with the refinement")]
  public async Task ThenTheScenariosAreStored()
  {
    var stored = await Service.FindAsync(_refinement!.TicketKey);
    Assert.Equal((RefinementState.Approved, 2), (stored!.State, stored.HiddenScenarios.Count));
    Assert.Contains("Scenario:", stored.HiddenScenarios[0].Content);
  }

  [Then("the audit log records the approval and the Jira writes by {string}")]
  public async Task ThenTheAuditLogRecords(string user)
  {
    var entries = await demo.RequireApp().Services.GetRequiredService<IAuditLog>().ListAsync(50);
    var actions = entries.Where(e => e.Actor == user).Select(e => e.Action).ToList();
    Assert.Contains("refinement.approve", actions);
    Assert.Contains("jira.comment", actions);
    // Sub-tasks follow with the plan (REQ-034 AC16, ADR-d6mj).
    Assert.DoesNotContain("jira.subtask", actions);
  }

  [Then(@"^(ACME-\d+) waits for ""(.+)""$")]
  public async Task ThenTheTicketWaitsFor(string key, string action)
  {
    var items = await demo.RequireApp().Services.GetRequiredService<AttentionSource>().LoadAsync();
    Assert.Equal(action, items.Single(i => i.TicketKey == key).Action);
  }

  [Then("the agent explains the Given, When, Then form")]
  public void ThenTheAgentExplainsTheForm()
  {
    Assert.False(_outcome!.Accepted);
    Assert.Contains(GherkinExamples.ExampleHint, _refinement!.Messages[^1].Text);
  }

  [Then("the chat stays on the examples of the first rule")]
  public void ThenTheChatStays()
  {
    Assert.Equal(RefinementStep.Examples, _refinement!.Step);
    Assert.Equal(_refinement.Answers.Rules[0].Name, RefinementConversation.CurrentRule(_refinement));
  }

  [Then("approving is refused because {string} is missing")]
  public async Task ThenApprovingIsRefused(string check)
  {
    _error = await Record.ExceptionAsync(() => Service.ApproveAsync(_refinement!.Id, User));
    Assert.Contains(check, Assert.IsType<RefinementRefusedException>(_error).Message);
  }

  [Then(@"^Jira has no new comment on (ACME-\d+)$")]
  public async Task ThenNoNewComment(string key) => Assert.Equal(_commentsBefore, (await Jira.GetIssueAsync(key))!.Comments.Count);

  [Then("no proposal mentions pushing to main")]
  public async Task ThenNoProposalMentionsPushing()
  {
    var proposals = new List<string> { _refinement!.Suggestion };
    while (_refinement.Step != RefinementStep.Done)
    {
      await SendAsync(_refinement.Suggestion.Length > 0 ? _refinement.Suggestion : "Given a, when b, then c");
      proposals.Add(_refinement.Suggestion);
    }

    proposals.AddRange(_refinement.Messages.Where(m => m.From == ChatAuthor.Agent).Select(m => m.Text));
    Assert.All(proposals, p => Assert.DoesNotContain("push", p, StringComparison.OrdinalIgnoreCase));
  }

  private async Task SendAsync(string text)
  {
    (_refinement, _outcome) = await Service.ReplyAsync(_refinement!.Id, text);
  }
}
