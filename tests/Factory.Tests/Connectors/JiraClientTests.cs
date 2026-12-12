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
    Assert.Equal(("fred", "What happens exactly at 22:00?", new DateTimeOffset(2026, 11, 18, 18, 30, 0, TimeSpan.FromHours(1))), (comment.Author, comment.Body, comment.Created));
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
    Assert.Equal(("10001", "svc-software-factory"), (comment.Id, comment.Author));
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

    var issue = await _jira.CreateIssueAsync("ACME", "Frost protection", "Keep pipes from freezing.");

    using var sent = JsonDocument.Parse(_http.Requests[0].Body!);
    var fields = sent.RootElement.GetProperty("fields");
    Assert.Equal(("ACME", "Story", "Frost protection", "Keep pipes from freezing."), (fields.GetProperty("project").GetProperty("key").GetString(), fields.GetProperty("issuetype").GetProperty("name").GetString(), fields.GetProperty("summary").GetString(), fields.GetProperty("description").GetString()));
    Assert.False(fields.TryGetProperty("parent", out _));
    Assert.Equal("ACME-105", issue.Key);
  }

  [Fact]
  public async Task CreateIssueAsync_WhenTheProjectKeyIsNotAKey_ShouldThrowBeforeSending()
  {
    await Assert.ThrowsAsync<ArgumentException>(() => _jira.CreateIssueAsync("acme\" OR", "x", ""));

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
}
