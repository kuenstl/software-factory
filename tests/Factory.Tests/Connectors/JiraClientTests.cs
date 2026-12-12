using System.Net;
using System.Text.Json;
using Factory.Connectors.Jira;
using Factory.Core.Ports;
using Factory.Tests.Support;

namespace Factory.Tests.Connectors;

/// <summary>REQ-015: one recorded-response test per Jira call (endpoints in docs/api-notes/jira.md).</summary>
public class JiraClientTests
{
  private const string Fields = "summary,description,status,issuetype,parent,customfield_10200";
  private const string Jql = "project%20%3D%20%22ACME%22%20ORDER%20BY%20key%20ASC";
  private readonly RecordedHttp _http = new();
  private readonly JiraClient _jira;

  public JiraClientTests()
  {
    _jira = new JiraClient(_http.Client("https://jira.example.test/"), new JiraOptions { AcceptanceCriteriaField = "customfield_10200", PageSize = 2 });
  }

  [Fact]
  public async Task ListIssuesAsync_WhenResultsSpanTwoPages_ShouldReadBothPagesInOrder()
  {
    _http.Expect(HttpMethod.Get, $"/rest/api/2/search?jql={Jql}&startAt=0&maxResults=2&fields={Fields}", HttpStatusCode.OK, "jira/search-page1.json")
       .Expect(HttpMethod.Get, $"/rest/api/2/search?jql={Jql}&startAt=2&maxResults=2&fields={Fields}", HttpStatusCode.OK, "jira/search-page2.json");

    var issues = await _jira.ListIssuesAsync("ACME");

    Assert.Equal(["ACME-101", "ACME-102", "ACME-103"], issues.Select(i => i.Key));
    Assert.True(_http.AllUsed);
  }

  [Fact]
  public async Task ListIssuesAsync_WhenASignInPageAnswersInsteadOfJira_ShouldThrowAConnectorError()
  {
    // An SSO or proxy page that answers 200 with HTML (REQ-031 AC5: reported, not a crash).
    _http.Expect(HttpMethod.Get, $"/rest/api/2/search?jql={Jql}&startAt=0&maxResults=2&fields={Fields}", HttpStatusCode.OK, "jira/sso-login-page.html", "text/html");

    var error = await Assert.ThrowsAsync<ConnectorException>(() => _jira.ListIssuesAsync("ACME"));

    Assert.Contains("not the expected JSON (text/html)", error.Message);
  }

  [Fact]
  public async Task ListIssuesAsync_WhenFieldsAreSet_ShouldMapStatusTypeAndAcceptanceCriteria()
  {
    _http.Expect(HttpMethod.Get, $"/rest/api/2/search?jql={Jql}&startAt=0&maxResults=2&fields={Fields}", HttpStatusCode.OK, "jira/search-page1.json")
       .Expect(HttpMethod.Get, $"/rest/api/2/search?jql={Jql}&startAt=2&maxResults=2&fields={Fields}", HttpStatusCode.OK, "jira/search-page2.json");

    var first = (await _jira.ListIssuesAsync("ACME"))[0];

    Assert.Equal(
      ("Story", "To Do", 2, "Outside those hours the set target applies"),
      (first.IssueType, first.Status, first.AcceptanceCriteria.Count, first.AcceptanceCriteria[1]));
  }

  [Fact]
  public async Task ListIssuesAsync_WhenDescriptionIsNull_ShouldMapToEmptyText()
  {
    _http.Expect(HttpMethod.Get, $"/rest/api/2/search?jql={Jql}&startAt=0&maxResults=2&fields={Fields}", HttpStatusCode.OK, "jira/search-page1.json")
       .Expect(HttpMethod.Get, $"/rest/api/2/search?jql={Jql}&startAt=2&maxResults=2&fields={Fields}", HttpStatusCode.OK, "jira/search-page2.json");

    var second = (await _jira.ListIssuesAsync("ACME"))[1];

    Assert.Equal(("", 0), (second.Description, second.AcceptanceCriteria.Count));
  }

  [Theory]
  [InlineData("acme")]
  [InlineData("ACME\" OR project = \"SECRET")]
  public async Task ListIssuesAsync_WhenProjectKeyIsNotAKey_ShouldRejectItWithoutCallingJira(string key)
  {
    await Assert.ThrowsAsync<ArgumentException>(() => _jira.ListIssuesAsync(key));

    Assert.Empty(_http.Requests);
  }

  [Fact]
  public async Task GetIssueAsync_WhenIssueExists_ShouldReadTheIssueAndItsComments()
  {
    _http.Expect(HttpMethod.Get, $"/rest/api/2/issue/ACME-101?fields={Fields}", HttpStatusCode.OK, "jira/issue-ACME-101.json")
       .Expect(HttpMethod.Get, "/rest/api/2/issue/ACME-101/comment?startAt=0&maxResults=2", HttpStatusCode.OK, "jira/comments-ACME-101.json");

    var issue = await _jira.GetIssueAsync("ACME-101");

    var comment = Assert.Single(issue!.Comments);
    Assert.Equal(("fred", "What happens exactly at 22:00?", new DateTimeOffset(2026, 12, 12, 23, 22, 33, 965, TimeSpan.Zero)), (comment.Author, comment.Body, comment.Created));
  }

  [Fact]
  public async Task GetIssueAsync_WhenIssueDoesNotExist_ShouldReturnNull()
  {
    _http.Expect(HttpMethod.Get, $"/rest/api/2/issue/ACME-999?fields={Fields}", HttpStatusCode.NotFound, "jira/error-404.json");

    Assert.Null(await _jira.GetIssueAsync("ACME-999"));
  }

  [Fact]
  public async Task AddCommentAsync_WhenIssueExists_ShouldPostTheBodyAndReturnTheCreatedComment()
  {
    _http.Expect(HttpMethod.Post, "/rest/api/2/issue/ACME-101/comment", HttpStatusCode.Created, "jira/comment-created.json");

    var comment = await _jira.AddCommentAsync("ACME-101", "Spec approved");

    Assert.Equal("""{"body":"Spec approved"}""", _http.Requests.Single().Body);
    Assert.Equal(("10105", "svc-software-factory"), (comment.Id, comment.Author));
  }

  [Fact]
  public async Task AddCommentAsync_WhenIssueDoesNotExist_ShouldThrowKeyNotFound()
  {
    _http.Expect(HttpMethod.Post, "/rest/api/2/issue/ACME-999/comment", HttpStatusCode.NotFound, "jira/error-404.json");

    await Assert.ThrowsAsync<KeyNotFoundException>(() => _jira.AddCommentAsync("ACME-999", "x"));
  }

  [Fact]
  public async Task CreateSubTaskAsync_WhenParentExists_ShouldPostTheSubTaskFieldsAndReadItBack()
  {
    _http.Expect(HttpMethod.Post, "/rest/api/2/issue", HttpStatusCode.Created, "jira/issue-created.json")
       .Expect(HttpMethod.Get, $"/rest/api/2/issue/ACME-105?fields={Fields}", HttpStatusCode.OK, "jira/issue-ACME-105.json")
       .Expect(HttpMethod.Get, "/rest/api/2/issue/ACME-105/comment?startAt=0&maxResults=2", HttpStatusCode.OK, "jira/comments-empty.json");

    var subTask = await _jira.CreateSubTaskAsync("ACME-101", "Add the setback constant", "");

    using var sent = JsonDocument.Parse(_http.Requests[0].Body!);
    var fields = sent.RootElement.GetProperty("fields");
    Assert.Equal(("ACME", "ACME-101", "Sub-task"), (fields.GetProperty("project").GetProperty("key").GetString(), fields.GetProperty("parent").GetProperty("key").GetString(), fields.GetProperty("issuetype").GetProperty("name").GetString()));
    Assert.Equal(("ACME-105", "ACME-101", "Sub-task"), (subTask.Key, subTask.ParentKey, subTask.IssueType));
  }

  [Fact]
  public async Task CreateSubTaskAsync_WhenJiraRejectsTheFields_ShouldThrowWithJirasMessage()
  {
    _http.Expect(HttpMethod.Post, "/rest/api/2/issue", HttpStatusCode.BadRequest, "jira/error-400.json");

    var error = await Assert.ThrowsAsync<ConnectorException>(() => _jira.CreateSubTaskAsync("ACME-101", "x", ""));

    Assert.Equal((HttpStatusCode.BadRequest, true), (error.Status, error.Message.Contains("issuetype: The issue type selected is invalid.")));
  }

  [Fact]
  public async Task CreateIssueAsync_WhenCalled_ShouldPostTheFeatureTypeWithoutAParentAndReadItBack()
  {
    _http.Expect(HttpMethod.Post, "/rest/api/2/issue", HttpStatusCode.Created, "jira/issue-created.json")
       .Expect(HttpMethod.Get, $"/rest/api/2/issue/ACME-105?fields={Fields}", HttpStatusCode.OK, "jira/issue-ACME-105.json")
       .Expect(HttpMethod.Get, "/rest/api/2/issue/ACME-105/comment?startAt=0&maxResults=2", HttpStatusCode.OK, "jira/comments-empty.json");

    var issue = await _jira.CreateIssueAsync("ACME", new NewIssue("Frost protection", "Keep pipes from freezing."));

    using var sent = JsonDocument.Parse(_http.Requests[0].Body!);
    var fields = sent.RootElement.GetProperty("fields");
    Assert.Equal(("ACME", "Story", "Frost protection", "Keep pipes from freezing."), (fields.GetProperty("project").GetProperty("key").GetString(), fields.GetProperty("issuetype").GetProperty("name").GetString(), fields.GetProperty("summary").GetString(), fields.GetProperty("description").GetString()));
    Assert.False(fields.TryGetProperty("parent", out _));
    Assert.Equal("ACME-105", issue.Key);
  }

  [Fact]
  public async Task CreateIssueAsync_WhenTheProjectKeyIsNotAKey_ShouldThrowBeforeSending()
  {
    await Assert.ThrowsAsync<ArgumentException>(() => _jira.CreateIssueAsync("acme\" OR", new NewIssue("x", "")));

    Assert.Empty(_http.Requests);
  }

  [Fact]
  public async Task AnyCall_WhenSent_ShouldCarryTheTokenAsBearerHeader()
  {
    _http.Expect(HttpMethod.Post, "/rest/api/2/issue/ACME-101/comment", HttpStatusCode.Created, "jira/comment-created.json");

    await _jira.AddCommentAsync("ACME-101", "x");

    Assert.Equal($"Bearer {RecordedHttp.Token}", _http.Requests.Single().Authorization);
  }

  [Fact]
  public async Task AnyCall_WhenBaseUrlHasAContextPath_ShouldKeepIt()
  {
    var http = new RecordedHttp().Expect(HttpMethod.Post, "/jira/rest/api/2/issue/ACME-101/comment", HttpStatusCode.Created, "jira/comment-created.json");
    var jira = new JiraClient(http.Client(new JiraOptions { BaseUrl = "https://example.test/jira" }.BaseUri("Jira").AbsoluteUri), new JiraOptions());

    await jira.AddCommentAsync("ACME-101", "x");

    Assert.True(http.AllUsed);
  }

  [Theory]
  [InlineData("2012-07-06T18:30:00.000+0000", 0)]
  [InlineData("2026-11-18T18:30:00.000+0100", 1)]
  [InlineData("2026-11-18T18:30:00.000-0530", -5.5)]
  public void ParseTime_WhenGivenJirasFormat_ShouldKeepTheOffset(string value, double offsetHours)
  {
    Assert.Equal(TimeSpan.FromHours(offsetHours), JiraClient.ParseTime(value).Offset);
  }

  [Fact]
  public async Task CheckConnectionAsync_WhenTheTokenSignsIn_ShouldNameTheUser()
  {
    _http.Expect(HttpMethod.Get, "/rest/api/2/myself", HttpStatusCode.OK, "jira/myself.json");

    Assert.Equal("signed in as Factory Bot (factory-bot)", await _jira.CheckConnectionAsync());
  }

  [Fact]
  public async Task CheckConnectionAsync_WhenJiraRefusesTheToken_ShouldThrowAConnectorErrorWithTheStatus()
  {
    _http.Expect(HttpMethod.Get, "/rest/api/2/myself", HttpStatusCode.Unauthorized);

    var error = await Assert.ThrowsAsync<ConnectorException>(() => _jira.CheckConnectionAsync());

    Assert.Equal(HttpStatusCode.Unauthorized, error.Status);
  }

  [Fact]
  public void BrowseUrl_WhenJiraHasAContextPath_ShouldKeepIt()
  {
    // REQ-002 AC28: the issue's page in Jira's web UI.
    var uri = new JiraOptions { BaseUrl = "https://example.test/jira" }.BaseUri("Jira");

    Assert.Equal("https://example.test/jira/browse/ACME-16", JiraClient.BrowseUrl(uri, "ACME-16").AbsoluteUri);
  }

  // REQ-jby9: a customised Jira DC project.

  private static JiraClient Client(RecordedHttp http, JiraOptions options) => new(http.Client("https://jira.example.test/"), options);

  private static string SearchPath(string jql, int startAt = 0) =>
    $"/rest/api/2/search?jql={Uri.EscapeDataString(jql)}&startAt={startAt}&maxResults=2&fields=summary,description,status,issuetype,parent";

  private static JsonElement SentFields(RecordedHttp http, int index = 0) =>
    JsonDocument.Parse(http.Requests[index].Body!).RootElement.GetProperty("fields").Clone();

  private static RecordedHttp ExpectCreated(RecordedHttp http, string fields = "summary,description,status,issuetype,parent") =>
    http.Expect(HttpMethod.Post, "/rest/api/2/issue", HttpStatusCode.Created, "jira/issue-created.json")
      .Expect(HttpMethod.Get, $"/rest/api/2/issue/ACME-105?fields={fields}", HttpStatusCode.OK, "jira/issue-ACME-105.json")
      .Expect(HttpMethod.Get, "/rest/api/2/issue/ACME-105/comment?startAt=0&maxResults=2", HttpStatusCode.OK, "jira/comments-empty.json");

  [Fact]
  public async Task ListIssuesAsync_WhenAJqlConditionIsSet_ShouldAddItToTheProjectClause()
  {
    var http = new RecordedHttp().Expect(HttpMethod.Get, SearchPath("project = \"ACME\" AND (statusCategory != Done) ORDER BY key ASC"), HttpStatusCode.OK, "jira/search-translated-subtask.json");

    var issues = await Client(http, new JiraOptions { PageSize = 2, Jql = " statusCategory != Done " }).ListIssuesAsync("ACME");

    Assert.Equal(2, issues.Count);
    Assert.True(http.AllUsed);
  }

  [Fact]
  public async Task ListIssuesAsync_WhenTheSubTaskTypeIsTranslated_ShouldMarkItAsASubTaskByJirasFlag()
  {
    var http = new RecordedHttp().Expect(HttpMethod.Get, SearchPath("project = \"ACME\" ORDER BY key ASC"), HttpStatusCode.OK, "jira/search-translated-subtask.json");

    var issues = await Client(http, new JiraOptions { PageSize = 2 }).ListIssuesAsync("ACME");

    Assert.Equal([("ACME-101", false), ("ACME-105", true)], issues.Select(i => (i.Key, i.IsSubTask)));
    Assert.Equal("Sub-Task", issues[1].IssueType); // Jira 9.12's German name of the sub-task type
  }

  [Fact]
  public async Task CreateSubTaskAsync_WhenSubTaskFieldsAreSet_ShouldSendTheirJsonValues()
  {
    var http = ExpectCreated(new RecordedHttp());
    var options = new JiraOptions { PageSize = 2, SubTaskFields = { ["components"] = """[{"name":"Backend"}]""" } };

    await Client(http, options).CreateSubTaskAsync("ACME-101", "Add the setback constant", "");

    Assert.Equal("Backend", SentFields(http).GetProperty("components")[0].GetProperty("name").GetString());
  }

  [Fact]
  public async Task CreateIssueAsync_WhenFeatureFieldsAreSet_ShouldSendThemBesideTheFactorysOwn()
  {
    var http = ExpectCreated(new RecordedHttp());
    var options = new JiraOptions { PageSize = 2, FeatureFields = { ["components"] = """[{"name":"Backend"}]""", ["customfield_10106"] = "5", ["customfield_10300"] = """{"value":"Thermostat"}""" } };

    await Client(http, options).CreateIssueAsync("ACME", new NewIssue("Frost protection", "Keep pipes from freezing."));

    var fields = SentFields(http);
    Assert.Equal(
      ("Backend", 5, "Thermostat", "Frost protection", "Story"),
      (fields.GetProperty("components")[0].GetProperty("name").GetString(), fields.GetProperty("customfield_10106").GetInt32(), fields.GetProperty("customfield_10300").GetProperty("value").GetString(),
        fields.GetProperty("summary").GetString(), fields.GetProperty("issuetype").GetProperty("name").GetString()));
  }

  [Fact]
  public async Task CreateIssueAsync_WhenAListedTypeIsChosen_ShouldCreateThatType()
  {
    var http = ExpectCreated(new RecordedHttp());

    await Client(http, new JiraOptions { PageSize = 2, FeatureIssueTypes = ["Story", "Bug"] }).CreateIssueAsync("ACME", new NewIssue("Frost protection", "") { IssueType = "bug" });

    Assert.Equal("Bug", SentFields(http).GetProperty("issuetype").GetProperty("name").GetString());
  }

  [Fact]
  public async Task CreateIssueAsync_WhenTheTypeIsNotListed_ShouldThrowBeforeSending()
  {
    var http = new RecordedHttp();

    await Assert.ThrowsAsync<ArgumentException>(() => Client(http, new JiraOptions { FeatureIssueTypes = ["Story", "Bug"] }).CreateIssueAsync("ACME", new NewIssue("x", "") { IssueType = "Task" }));

    Assert.Empty(http.Requests);
  }

  [Fact]
  public async Task CreateIssueAsync_WhenAnEpicIsCreatedAndEpicNameFieldIsSet_ShouldGiveItTheSummary()
  {
    var http = ExpectCreated(new RecordedHttp());
    var options = new JiraOptions { PageSize = 2, FeatureIssueTypes = ["Story", "Epic"], EpicNameField = "customfield_10104", EpicLinkField = "customfield_10101" };

    await Client(http, options).CreateIssueAsync("ACME", new NewIssue("Frost protection", "") { IssueType = "Epic", RelatedIssues = ["ACME-90"] });

    var fields = SentFields(http);
    Assert.Equal("Frost protection", fields.GetProperty("customfield_10104").GetString());
    Assert.False(fields.TryGetProperty("customfield_10101", out _));
  }

  [Fact]
  public async Task CreateIssueAsync_WhenTheContextHoldsAnEpic_ShouldLinkTheNewIssueToIt()
  {
    var http = new RecordedHttp()
      .Expect(HttpMethod.Get, "/rest/api/2/issue/ACME-101?fields=issuetype", HttpStatusCode.OK, "jira/issue-type-ACME-101.json")
      .Expect(HttpMethod.Get, "/rest/api/2/issue/ACME-90?fields=issuetype", HttpStatusCode.OK, "jira/issue-epic-ACME-90.json");
    ExpectCreated(http);

    await Client(http, new JiraOptions { PageSize = 2, EpicLinkField = "customfield_10101" })
      .CreateIssueAsync("ACME", new NewIssue("Frost protection", "") { RelatedIssues = ["ACME-101", "acme/webshop#3", "ACME-90"] });

    Assert.Equal("ACME-90", SentFields(http, 2).GetProperty("customfield_10101").GetString());
  }

  [Fact]
  public async Task CreateIssueAsync_WhenTheContextHoldsNoEpic_ShouldLeaveTheEpicLinkOut()
  {
    var http = new RecordedHttp().Expect(HttpMethod.Get, "/rest/api/2/issue/ACME-101?fields=issuetype", HttpStatusCode.OK, "jira/issue-type-ACME-101.json");
    ExpectCreated(http);

    await Client(http, new JiraOptions { PageSize = 2, EpicLinkField = "customfield_10101" }).CreateIssueAsync("ACME", new NewIssue("Frost protection", "") { RelatedIssues = ["ACME-101"] });

    Assert.False(SentFields(http, 1).TryGetProperty("customfield_10101", out _));
  }

  [Fact]
  public async Task CreateIssueAsync_WhenTheAcceptanceCriteriaFieldIsSet_ShouldWriteTheRulesOnePerLine()
  {
    ExpectCreated(_http, Fields);

    await _jira.CreateIssueAsync("ACME", new NewIssue("Frost protection", "") { AcceptanceCriteria = ["Frost: when below 5 °C, heat", "Off: never heat"] });

    Assert.Equal("* Frost: when below 5 °C, heat\n* Off: never heat", SentFields(_http).GetProperty("customfield_10200").GetString());
  }

  [Fact]
  public void StatusFor_WhenAStepHasAStatus_ShouldNameItAndOtherwiseNothing()
  {
    var jira = Client(new RecordedHttp(), new JiraOptions { Workflow = { RunStarted = " In Progress ", PullRequestOpened = " " } });

    Assert.Equal(("In Progress", null, null), (jira.StatusFor(WorkflowStep.RunStarted), jira.StatusFor(WorkflowStep.PullRequestOpened), jira.StatusFor(WorkflowStep.SpecApproved)));
  }

  [Fact]
  public async Task TransitionAsync_WhenATransitionLeadsToTheStatus_ShouldPostItsId()
  {
    _http.Expect(HttpMethod.Get, $"/rest/api/2/issue/ACME-101?fields={Fields}", HttpStatusCode.OK, "jira/issue-ACME-101.json")
      .Expect(HttpMethod.Get, "/rest/api/2/issue/ACME-101/transitions", HttpStatusCode.OK, "jira/transitions-ACME-101.json")
      .Expect(HttpMethod.Post, "/rest/api/2/issue/ACME-101/transitions", HttpStatusCode.NoContent);

    await _jira.TransitionAsync("ACME-101", "in progress");

    Assert.Equal("""{"transition":{"id":"11"}}""", _http.Requests[2].Body);
    Assert.True(_http.AllUsed);
  }

  [Fact]
  public async Task TransitionAsync_WhenTheIssueIsInTheStatusAlready_ShouldPostNothing()
  {
    _http.Expect(HttpMethod.Get, $"/rest/api/2/issue/ACME-101?fields={Fields}", HttpStatusCode.OK, "jira/issue-ACME-101.json");

    await _jira.TransitionAsync("ACME-101", "To Do");

    Assert.Single(_http.Requests);
  }

  [Fact]
  public async Task TransitionAsync_WhenNoTransitionLeadsToTheStatus_ShouldThrowNamingWhereItCanGo()
  {
    _http.Expect(HttpMethod.Get, $"/rest/api/2/issue/ACME-101?fields={Fields}", HttpStatusCode.OK, "jira/issue-ACME-101.json")
      .Expect(HttpMethod.Get, "/rest/api/2/issue/ACME-101/transitions", HttpStatusCode.OK, "jira/transitions-ACME-101.json");

    var error = await Assert.ThrowsAsync<InvalidOperationException>(() => _jira.TransitionAsync("ACME-101", "In Review"));

    Assert.Equal("ACME-101 has no transition from 'To Do' to 'In Review' (it can go to 'In Progress', 'Done')", error.Message);
  }

  [Fact]
  public async Task TransitionAsync_WhenTheIssueDoesNotExist_ShouldThrowKeyNotFound()
  {
    _http.Expect(HttpMethod.Get, $"/rest/api/2/issue/ACME-999?fields={Fields}", HttpStatusCode.NotFound, "jira/error-404.json");

    await Assert.ThrowsAsync<KeyNotFoundException>(() => _jira.TransitionAsync("ACME-999", "In Progress"));
  }

  // Recorded with pages of 50 (tools/jira-sandbox/record.mjs): each list fits on one page. Jira lists
  // Sub-task (10002) before Story (10100), and the client reads their fields in that order.
  private const int MetaPageSize = 50;

  private static RecordedHttp ExpectCreateMeta(RecordedHttp http) =>
    http.Expect(HttpMethod.Get, "/rest/api/2/myself", HttpStatusCode.OK, "jira/myself.json")
      .Expect(HttpMethod.Get, "/rest/api/2/issue/createmeta/ACME/issuetypes?startAt=0&maxResults=50", HttpStatusCode.OK, "jira/createmeta-issuetypes.json")
      .Expect(HttpMethod.Get, "/rest/api/2/issue/createmeta/ACME/issuetypes/10002?startAt=0&maxResults=50", HttpStatusCode.OK, "jira/createmeta-subtask.json")
      .Expect(HttpMethod.Get, "/rest/api/2/issue/createmeta/ACME/issuetypes/10100?startAt=0&maxResults=50", HttpStatusCode.OK, "jira/createmeta-story.json");

  [Fact]
  public async Task CheckProjectAsync_WhenTheProjectTakesTheFactorysIssues_ShouldNameTheUserAndTheTypes()
  {
    var http = ExpectCreateMeta(new RecordedHttp());
    // The required Component/s of the recording holds for every issue type, sub-tasks too.
    var options = new JiraOptions
    {
      PageSize = MetaPageSize,
      AcceptanceCriteriaField = "customfield_10200",
      FeatureFields = { ["components"] = """[{"name":"Backend"}]""" },
      SubTaskFields = { ["components"] = """[{"name":"Backend"}]""" },
    };

    Assert.Equal("signed in as Factory Bot (factory-bot); ACME takes Story, Sub-task", await Client(http, options).CheckProjectAsync("ACME"));
    Assert.True(http.AllUsed);
  }

  [Fact]
  public async Task CheckProjectAsync_WhenARequiredFieldHasNoValue_ShouldNameTheFieldAndTheSetting()
  {
    var http = ExpectCreateMeta(new RecordedHttp());

    var error = await Assert.ThrowsAsync<ConnectorException>(() => Client(http, new JiraOptions { PageSize = MetaPageSize }).CheckProjectAsync("ACME"));

    Assert.Equal(
      "Jira: signed in as Factory Bot (factory-bot), but project ACME does not fit the factory: 'Story': required field 'Component/s' (components) has no default; give it a value in Factory:Jira:FeatureFields:components; "
        + "'Sub-task': required field 'Component/s' (components) has no default; give it a value in Factory:Jira:SubTaskFields:components",
      error.Message);
  }

  [Fact]
  public async Task CheckProjectAsync_WhenTheProjectDoesNotExist_ShouldSaySo()
  {
    var http = new RecordedHttp()
      .Expect(HttpMethod.Get, "/rest/api/2/myself", HttpStatusCode.OK, "jira/myself.json")
      .Expect(HttpMethod.Get, "/rest/api/2/issue/createmeta/NOPE/issuetypes?startAt=0&maxResults=50", HttpStatusCode.BadRequest, "jira/error-400-createmeta.json"); // Jira 9.12: no body

    var error = await Assert.ThrowsAsync<ConnectorException>(() => Client(http, new JiraOptions { PageSize = MetaPageSize }).CheckProjectAsync("NOPE"));

    Assert.Contains("project NOPE does not exist or the factory's user cannot create issues in it", error.Message);
  }

  [Fact]
  public async Task CheckProjectAsync_WhenTheJqlConditionIsNotValid_ShouldSaySo()
  {
    var http = ExpectCreateMeta(new RecordedHttp())
      .Expect(HttpMethod.Get, $"/rest/api/2/search?jql={Uri.EscapeDataString("project = \"ACME\" AND (statusKategorie != Done)")}&maxResults=0&fields=summary", HttpStatusCode.BadRequest, "jira/error-400-jql.json");
    // Jira's field names ignore case (statuscategory is valid); a field name in German is not.
    var options = new JiraOptions { PageSize = MetaPageSize, Jql = "statusKategorie != Done", FeatureFields = { ["components"] = "[]" } };

    var error = await Assert.ThrowsAsync<ConnectorException>(() => Client(http, options).CheckProjectAsync("ACME"));

    Assert.Contains("Factory:Jira:Jql is not valid JQL", error.Message);
    Assert.Contains("Field 'statusKategorie' does not exist", error.Message);
  }
}
