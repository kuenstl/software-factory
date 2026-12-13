using System.Net;
using System.Text.Json;
using Factory.Connectors.Jira;
using Factory.Core.Domain;
using Factory.Core.Ports;
using Factory.Tests.Support;
using Factory.Web.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Reqnroll;

namespace Factory.Tests.Acceptance.Steps;

/// <summary>Step bindings of JiraProjectFit.feature (REQ-jby9). One instance per scenario.</summary>
[Binding]
public sealed class JiraProjectFitSteps : IDisposable
{
  private const string ReadFields = "summary,description,status,issuetype,parent";
  private readonly RecordedHttp _http = new();
  private readonly JiraOptions _options = new() { PageSize = 2 };
  private IReadOnlyList<Issue> _issues = [];
  private Exception? _error;
  private DemoApp? _app;
  private Refinement? _feature;

  private JiraClient Client => new(_http.Client("https://jira.example.test/"), _options);

  private static string Search(string jql) =>
    $"/rest/api/2/search?jql={Uri.EscapeDataString(jql)}&startAt=0&maxResults=2&fields={ReadFields}";

  private void ExpectCreated() =>
    _http.Expect(HttpMethod.Post, "/rest/api/2/issue", HttpStatusCode.Created, "jira/issue-created.json")
      .Expect(HttpMethod.Get, $"/rest/api/2/issue/ACME-105?fields={ReadFields}", HttpStatusCode.OK, "jira/issue-ACME-105.json")
      .Expect(HttpMethod.Get, "/rest/api/2/issue/ACME-105/comment?startAt=0&maxResults=2", HttpStatusCode.OK, "jira/comments-empty.json");

  private JsonElement SentIssueFields() =>
    JsonDocument.Parse(_http.Requests.Single(r => r.Method == HttpMethod.Post).Body!).RootElement.GetProperty("fields").Clone();

  [Given(@"^Jira lists ACME-101 as a Story and ACME-105 as a ""Sub-Task"" of a sub-task type, as a German Jira does$")]
  public void GivenATranslatedSubTaskType() =>
    _http.Expect(HttpMethod.Get, Search("project = \"ACME\" ORDER BY key ASC"), HttpStatusCode.OK, "jira/search-translated-subtask.json");

  [Given("the Jira sync condition is {string}")]
  public void GivenTheSyncCondition(string jql)
  {
    _options.Jql = jql;
    _http.Expect(HttpMethod.Get, Search($"project = \"ACME\" AND ({jql}) ORDER BY key ASC"), HttpStatusCode.OK, "jira/search-translated-subtask.json");
  }

  [When("the factory reads the issues of project {word} from Jira")]
  public async Task WhenTheFactoryReadsTheIssues(string project) => _issues = await Client.ListIssuesAsync(project);

  [Then("only {word} is read as a sub-task")]
  public void ThenOnlyIsASubTask(string key) => Assert.Equal([key], _issues.Where(i => i.IsSubTask).Select(i => i.Key));

  [Then("Jira is searched with (.+)$")]
  public void ThenJiraIsSearchedWith(string jql) =>
    Assert.Equal(Search(jql), Assert.Single(_http.Requests).PathAndQuery);

  [Given(@"^the Jira feature fields set (\S+) to (.+)$")]
  public void GivenTheFeatureFields(string field, string json) => _options.FeatureFields[field] = json;

  [Given(@"^the Epic Link field is (\S+) and (\S+) is an epic$")]
  public void GivenTheEpicLinkField(string field, string epic)
  {
    _options.EpicLinkField = field;
    _http.Expect(HttpMethod.Get, $"/rest/api/2/issue/{epic}?fields=issuetype", HttpStatusCode.OK, "jira/issue-epic-ACME-90.json");
  }

  [When(@"^the factory creates the new feature ""(.+)"" in Jira$")]
  public async Task WhenTheFactoryCreatesTheNewFeature(string summary)
  {
    ExpectCreated();
    await Client.CreateIssueAsync("ACME", new NewIssue(summary, ""));
  }

  [When(@"^the factory creates the new feature ""(.+)"" in Jira with (\S+) in its context$")]
  public async Task WhenTheFactoryCreatesTheNewFeatureWithContext(string summary, string related)
  {
    ExpectCreated();
    await Client.CreateIssueAsync("ACME", new NewIssue(summary, "") { RelatedIssues = [related] });
  }

  [Then(@"^Jira receives the new issue with (\S+) (\[.+\])$")]
  public void ThenJiraReceivesTheJson(string field, string json) =>
    Assert.Equal(JsonSerializer.Serialize(JsonDocument.Parse(json).RootElement), JsonSerializer.Serialize(SentIssueFields().GetProperty(field)));

  [Then(@"^Jira receives the new issue with (\S+) ""(.+)""$")]
  public void ThenJiraReceivesTheText(string field, string text) => Assert.Equal(text, SentIssueFields().GetProperty(field).GetString());

  [Given(@"^runs move tickets to ""(.+)"" and (\S+) can go there by transition (\d+)$")]
  public void GivenRunsMoveTickets(string status, string key, string transition)
  {
    _options.Workflow.RunStarted = status;
    _http.Expect(HttpMethod.Get, $"/rest/api/2/issue/{key}?fields={ReadFields}", HttpStatusCode.OK, "jira/issue-ACME-101.json")
      .Expect(HttpMethod.Get, $"/rest/api/2/issue/{key}/transitions", HttpStatusCode.OK, "jira/transitions-ACME-101.json")
      .Expect(HttpMethod.Post, $"/rest/api/2/issue/{key}/transitions", HttpStatusCode.NoContent);
  }

  [When("the factory moves {word} because a run started")]
  public async Task WhenTheFactoryMoves(string key)
  {
    var jira = Client;
    await jira.TransitionAsync(key, jira.StatusFor(WorkflowStep.RunStarted)!);
  }

  [Then("Jira performs transition {word} on {word}")]
  public void ThenJiraPerformsTransition(string id, string key)
  {
    var post = _http.Requests.Single(r => r.Method == HttpMethod.Post);
    Assert.Equal(($"/rest/api/2/issue/{key}/transitions", $$$"""{"transition":{"id":"{{{id}}}"}}"""), (post.PathAndQuery, post.Body));
  }

  [Given("project {word} requires Component\\/s on a Story and the factory gives it no value")]
  public void GivenAProjectWithARequiredField(string project)
  {
    // Recorded with pages of 50 (tools/jira-sandbox/record.mjs); Jira lists Sub-task (10002) before Story (10100).
    _options.PageSize = 50;
    _http.Expect(HttpMethod.Get, "/rest/api/2/myself", HttpStatusCode.OK, "jira/myself.json")
      .Expect(HttpMethod.Get, $"/rest/api/2/issue/createmeta/{project}/issuetypes?startAt=0&maxResults=50", HttpStatusCode.OK, "jira/createmeta-issuetypes.json")
      .Expect(HttpMethod.Get, $"/rest/api/2/issue/createmeta/{project}/issuetypes/10002?startAt=0&maxResults=50", HttpStatusCode.OK, "jira/createmeta-subtask.json")
      .Expect(HttpMethod.Get, $"/rest/api/2/issue/createmeta/{project}/issuetypes/10100?startAt=0&maxResults=50", HttpStatusCode.OK, "jira/createmeta-story.json");
  }

  [When("the health page checks the Jira project {word}")]
  public async Task WhenTheHealthPageChecks(string project) => _error = await Record.ExceptionAsync(() => Client.CheckProjectAsync(project));

  [Then("the check fails naming {string} and {string}")]
  public void ThenTheCheckFailsNaming(string first, string second)
  {
    var message = Assert.IsType<ConnectorException>(_error).Message;
    Assert.Contains(first, message);
    Assert.Contains(second, message);
  }

  [Given(@"^a new feature ""(.+)"" drafted in demo mode$")]
  public async Task GivenANewFeatureDrafted(string idea)
  {
    _app = new DemoApp();
    var service = _app.Services.GetRequiredService<RefinementService>();
    _feature = await service.StartNewFeatureAsync(idea, "dev");
    while (_feature.Step != RefinementStep.Done)
    {
      (_feature, _) = await service.ReplyAsync(_feature.Id, _feature.Suggestion);
    }
  }

  [When("the developer chooses {word} as its issue type and approves it")]
  public async Task WhenTheDeveloperChooses(string type)
  {
    var service = _app!.Services.GetRequiredService<RefinementService>();
    await service.UpdateDraftAsync(_feature!.Id, _feature.Spec, _feature.SubTasks, issueType: type);
    _feature = await service.CheckAndApproveAsync(_feature.Id, "dev");
  }

  [Then("its Jira issue is a {word}")]
  public async Task ThenItsJiraIssueIsA(string type) =>
    Assert.Equal(type, (await _app!.Services.GetRequiredService<IIssueTracker>().GetIssueAsync(_feature!.TicketKey))!.IssueType);

  public void Dispose() => _app?.Dispose();
}
