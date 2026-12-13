using Factory.Core.Audit;
using Factory.Core.Domain;
using Factory.Core.Refinement;
using Factory.Executors.Copilot;
using Factory.Tests.Support;
using Factory.Web.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Reqnroll;

namespace Factory.Tests.Acceptance.Steps;

/// <summary>
/// Step bindings of RefinementContext.feature (REQ-037). Part of <see cref="RefinementSteps"/>, so the
/// scenarios share its refinement with the steps of RefinementChat.feature.
/// </summary>
public sealed partial class RefinementSteps
{
  private int _issuesBefore;

  [When(@"^I add the Jira issue (ACME-\d+) as context$")]
  public async Task WhenIAddTheJiraIssue(string key) => _refinement = await Service.AddJiraContextAsync(_refinement!.Id, key, User);

  [When("I add the file {string} with {string} as context")]
  public async Task WhenIAddTheFile(string name, string content) => _refinement = await Service.AddFileContextAsync(_refinement!.Id, name, content, User);

  [When("I add the GitHub issue {string} as context")]
  public async Task WhenIAddTheGitHubIssue(string reference) => _refinement = await Service.AddGitHubContextAsync(_refinement!.Id, reference, User);

  [When("I remove the context {string}")]
  public async Task WhenIRemoveTheContext(string label)
  {
    var item = _refinement!.Context.Single(c => RefinementContext.Label(c) == label);
    _refinement = await Service.RemoveContextAsync(_refinement.Id, item.Kind, item.Reference, User);
  }

  [When("I add a PDF {string} saying {string} as context")]
  public async Task WhenIAddAPdf(string name, string text) =>
    _refinement = await Service.AddDocumentContextAsync(_refinement!.Id, name, TestDocuments.Pdf(text), User);

  [When("I add a Word document {string} saying {string} as context")]
  public async Task WhenIAddAWordDocument(string name, string text) =>
    _refinement = await Service.AddDocumentContextAsync(_refinement!.Id, name, TestDocuments.Word("", "", text), User);

  [Then("the agent's prompt carries {string} and {string}")]
  public async Task ThenThePromptCarries(string first, string second)
  {
    var ticket = (await demo.RequireApp().Services.GetRequiredService<TicketQueries>().FindAsync(_refinement!.TicketKey))!;
    var prompt = CopilotRefinementAgent.Prompt(new RefinementPrompt(ticket, _refinement.Step, _refinement.Answers, null, "", _refinement.Context));
    Assert.Contains(first, prompt);
    Assert.Contains(second, prompt);
  }

  [Then(@"^adding the document ""(.+)""(?: without text| with broken content)? is refused because ""(.+)""$")]
  public async Task ThenAddingTheDocumentIsRefused(string name, string reason)
  {
    var bytes = name switch
    {
      "scan.pdf" => TestDocuments.Pdf(" "),
      _ => "not a document"u8.ToArray(),
    };
    var error = await Assert.ThrowsAsync<RefinementRefusedException>(() => Service.AddDocumentContextAsync(_refinement!.Id, name, bytes, User));
    Assert.Contains(reason, error.Message);
  }

  [When("I start over")]
  public async Task WhenIStartOver() => _refinement = await Service.RestartAsync(_refinement!.Id, User);

  [When("I start a new feature with {string}")]
  public async Task WhenIStartANewFeature(string opening)
  {
    _issuesBefore = (await Jira.ListIssuesAsync("ACME")).Count;
    _refinement = await Service.StartNewFeatureAsync(opening, User);
  }

  [Then("the new feature has no name yet")]
  public void ThenTheNewFeatureHasNoName() => Assert.Equal("", _refinement!.FeatureSummary);

  [Then("the new feature is named {string}")]
  public void ThenTheNewFeatureIsNamed(string name) => Assert.Equal(name, _refinement!.FeatureSummary);

  [When("I rename the new feature to {string} in the draft")]
  public async Task WhenIRenameTheNewFeature(string name) =>
    _refinement = await Service.UpdateDraftAsync(_refinement!.Id, _refinement.Spec, _refinement.SubTasks, name: name);

  [Then("the refinement has the context {string}")]
  public void ThenTheRefinementHasTheContext(string label) => Assert.Contains(label, _refinement!.Context.Select(RefinementContext.Label));

  [Then("the refinement has {int} item(s) of context")]
  public void ThenTheRefinementHasItems(int count) => Assert.Equal(count, _refinement!.Context.Count);

  [Then(@"^the agent asks the current step again and names (ACME-\d+)$")]
  public void ThenTheAgentAsksAgain(string key)
  {
    var last = _refinement!.Messages[^1];
    Assert.Equal(ChatAuthor.Agent, last.From);
    Assert.Contains($"I added Jira {key} to the context.", last.Text);
    Assert.Contains("what does this ticket change?", last.Text);
    Assert.Equal(RefinementStep.Idea, _refinement.Step);
  }

  [Then("the spec lists {string} under Context")]
  public void ThenTheSpecListsTheContext(string label)
  {
    var context = _refinement!.Spec[_refinement.Spec.IndexOf("## Context", StringComparison.Ordinal)..];
    Assert.Contains("- " + label, context);
  }

  [Then("the audit log records adding and removing context by {string}")]
  public async Task ThenTheAuditLogRecordsContext(string user)
  {
    var actions = (await demo.RequireApp().Services.GetRequiredService<IAuditLog>().ListAsync(50)).Where(e => e.Actor == user).Select(e => e.Action).ToList();
    Assert.Equal(2, actions.Count(a => a == "refinement.context.add"));
    Assert.Single(actions, a => a == "refinement.context.remove");
  }

  [Then(@"^adding the Jira issue (ACME-\d+) as context is refused because ""(.+)""$")]
  public async Task ThenAddingTheJiraIssueIsRefused(string key, string reason)
  {
    var error = await Assert.ThrowsAsync<RefinementRefusedException>(() => Service.AddJiraContextAsync(_refinement!.Id, key, User));
    Assert.Contains(reason, error.Message);
  }

  [Then("adding a binary file as context is refused because {string}")]
  public async Task ThenAddingABinaryFileIsRefused(string reason)
  {
    var error = await Assert.ThrowsAsync<RefinementRefusedException>(() => Service.AddFileContextAsync(_refinement!.Id, "logo.png", "PNG\0\0\0", User));
    Assert.Contains(reason, error.Message);
  }

  [Then("the new feature waits in Needs you")]
  public async Task ThenTheNewFeatureWaits()
  {
    var items = await demo.RequireApp().Services.GetRequiredService<AttentionSource>().LoadAsync();
    var item = items.Single(i => i.RefinementId == _refinement!.Id);
    Assert.Equal(("New", Stage.Refine, $"refinement/new/{_refinement!.Id}"), (item.Subject, item.Stage, AttentionSource.PageOf(item)));
  }

  [Then("Jira has a new Story {string} with the idea and why")]
  public async Task ThenJiraHasANewStory(string summary)
  {
    var issues = await Jira.ListIssuesAsync("ACME");
    var story = Assert.Single(issues, i => i.Key == _refinement!.TicketKey);
    Assert.Equal(("Story", summary, null), (story.IssueType, story.Summary, story.ParentKey));
    Assert.Contains(_refinement!.Answers.Idea, story.Description);
    Assert.Contains("Why: " + _refinement.Answers.Why, story.Description);
    Assert.Equal(_issuesBefore + 1, issues.Count); // the story; sub-tasks follow with the plan (ADR-d6mj)
  }

  [Then("the new Story has the spec comment and no sub-task")]
  public Task ThenTheNewStoryHasTheSpecAndNoSubTask() => ThenTheNewStoryHasTheSpec(0);

  [Then("the new Story has the spec comment and {int} sub-task(s)")]
  public async Task ThenTheNewStoryHasTheSpec(int subTasks)
  {
    var story = (await Jira.GetIssueAsync(_refinement!.TicketKey))!;
    Assert.Contains($"# Spec: {story.Summary}", story.Comments[^1].Body);
    Assert.Equal(subTasks, (await Jira.ListIssuesAsync("ACME")).Count(i => i.ParentKey == story.Key));
  }

  [Then("the new Story is synced as a ticket with an approved refinement")]
  public async Task ThenTheNewStoryIsSynced()
  {
    var ticket = await demo.RequireApp().Services.GetRequiredService<TicketQueries>().FindAsync(_refinement!.TicketKey);
    Assert.Equal(_refinement.FeatureSummary, ticket!.Summary);
    var stored = await Service.FindAsync(_refinement.TicketKey);
    Assert.Equal((RefinementState.Approved, _refinement.Id), (stored!.State, stored.Id));
  }

  [Then("the hidden scenarios are named after the new Story")]
  public void ThenTheScenariosAreNamedAfterTheStory() =>
    Assert.All(_refinement!.HiddenScenarios, h => Assert.StartsWith(_refinement.TicketKey.ToLowerInvariant() + "-", h.FileName));

  [Then("the audit log records creating the Jira issue by {string}")]
  public async Task ThenTheAuditLogRecordsTheIssue(string user)
  {
    var entries = await demo.RequireApp().Services.GetRequiredService<IAuditLog>().ListAsync(50);
    Assert.Contains(entries, e => e.Actor == user && e.Action == "jira.issue" && e.Target == "ACME");
  }

  // REQ-037 AC12.
  [Then(@"^the agent's first turn says it added Jira (ACME-\d+)$")]
  public void ThenTheFirstTurnSaysItAdded(string key) =>
    Assert.StartsWith($"I added Jira {key} to the context.", _refinement!.Messages.First(m => m.From == ChatAuthor.Agent).Text);

  [Then("the audit log records adding {int} named issues by {string}")]
  public async Task ThenTheAuditLogRecordsNamedIssues(int count, string user)
  {
    var entries = await demo.RequireApp().Services.GetRequiredService<IAuditLog>().ListAsync(50);
    Assert.Equal(count, entries.Count(e => e.Actor == user && e.Action == "refinement.context.add" && e.Details.EndsWith("(named in the chat)", StringComparison.Ordinal)));
  }

  // REQ-037 AC1 (ADR-0074).
  [When("I answer {string} with the file {string} saying {string}")]
  public async Task WhenIAnswerWithTheFile(string answer, string name, string content) =>
    (_refinement, _outcome) = await Service.ReplyAsync(_refinement!.Id, answer, User, [new AttachedFile(name, content, null)]);

  [Then("answering {string} with a binary file is refused because {string}")]
  public async Task ThenAnsweringWithABinaryFileIsRefused(string answer, string reason)
  {
    var error = await Assert.ThrowsAsync<RefinementRefusedException>(() => Service.ReplyAsync(_refinement!.Id, answer, User, [new AttachedFile("logo.png", "PNG\0\0\0", null)]));
    Assert.Contains(reason, error.Message);
    _refinement = await Service.FindByIdAsync(_refinement!.Id);
  }

  [Then("the agent's last turn says {string}")]
  public void ThenTheLastTurnSays(string text)
  {
    var last = _refinement!.Messages[^1];
    Assert.Equal(ChatAuthor.Agent, last.From);
    Assert.StartsWith(text, last.Text);
  }

  [Then("the conversation has {int} turns")]
  public void ThenTheConversationHasTurns(int count) => Assert.Equal(count, _refinement!.Messages.Count);

  [Then("the audit log records adding the file {string} with an answer by {string}")]
  public async Task ThenTheAuditLogRecordsTheFile(string name, string user)
  {
    var entries = await demo.RequireApp().Services.GetRequiredService<IAuditLog>().ListAsync(50);
    Assert.Single(entries, e => e.Actor == user && e.Action == "refinement.context.add" && e.Details.EndsWith($"File {name} (sent with an answer)", StringComparison.Ordinal));
  }

  [When("I name {string} in the context")]
  public async Task WhenINameInTheContext(string text) => _refinement = await Service.AddMentionedContextAsync(_refinement!.Id, text, User);
}
