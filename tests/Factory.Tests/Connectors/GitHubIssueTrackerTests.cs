using System.Net;
using System.Text.Json;
using Factory.Connectors.GitHub;
using Factory.Core.Ports;
using Factory.Tests.Support;

namespace Factory.Tests.Connectors;

/// <summary>REQ-039: GitHub Issues as the issue tracker, one recorded-response test per call (docs/api-notes.md).</summary>
public class GitHubIssueTrackerTests
{
  private const string Repo = "/repos/acme/thermostat";
  private static readonly RepositoryRef Acme = new("acme", "thermostat");
  private readonly RecordedHttp _http = new();

  private GitHubIssueTracker Tracker(GitHubOptions? options = null) =>
    new(_http.Client("https://api.github.com/"), options ?? new GitHubOptions { PageSize = 2, IssueKeyPrefix = "flow" }, Acme);

  [Theory]
  [InlineData("", "thermostat", "thermostat")]
  [InlineData("", "Software.Factory", "software-factory")]
  [InlineData("Flow", "thermostat", "flow")]
  [InlineData("  Team Board!  ", "thermostat", "team-board")]
  public void Prefix_WhenConfiguredOrNot_ShouldBeTheNormalisedBoardOrRepositoryName(string configured, string repository, string expected)
  {
    Assert.Equal(expected, GitHubIssueKeys.Prefix(new GitHubOptions { IssueKeyPrefix = configured }, repository));
  }

  [Theory]
  [InlineData("42")]
  [InlineData("--")]
  public void Prefix_WhenItWouldNotStartWithALetter_ShouldRefuseToStart(string configured)
  {
    var error = Assert.Throws<InvalidOperationException>(() => GitHubIssueKeys.Prefix(new GitHubOptions { IssueKeyPrefix = configured }, "thermostat"));

    Assert.Contains("Factory:GitHub:IssueKeyPrefix", error.Message);
  }

  [Theory]
  [InlineData("flow-42", true, 42)]
  [InlineData("FLOW-7", true, 7)]
  [InlineData("flow-042", false, 0)]
  [InlineData("flow-", false, 0)]
  [InlineData("flow-4x", false, 0)]
  [InlineData("other-42", false, 0)]
  [InlineData("flow-99999999999", false, 0)]
  public void TryNumber_WhenGivenAKey_ShouldReadOnlyThePrefixAndAPositiveNumber(string key, bool expected, int number)
  {
    Assert.Equal((expected, number), (GitHubIssueKeys.TryNumber("flow", key, out var read), read));
  }

  [Fact]
  public async Task ListIssuesAsync_WhenTwoPagesHoldIssuesAndAPullRequest_ShouldListTheIssuesInNumberOrder()
  {
    _http.Expect(HttpMethod.Get, $"{Repo}/issues?state=open&sort=created&direction=asc&per_page=2&page=1", HttpStatusCode.OK, "github/issues-list-page1.json")
       .Expect(HttpMethod.Get, $"{Repo}/issues?state=open&sort=created&direction=asc&per_page=2&page=2", HttpStatusCode.OK, "github/issues-list-page2.json");

    var issues = await Tracker().ListIssuesAsync("flow");

    Assert.Equal(["flow-42", "flow-44"], issues.Select(i => i.Key));
    Assert.Equal(("Feature", null, "open"), (issues[0].IssueType, issues[0].ParentKey, issues[0].Status));
    Assert.Equal((GitHubIssueTracker.SubTaskType, "flow-42"), (issues[1].IssueType, issues[1].ParentKey));
    Assert.All(issues, i => Assert.Empty(i.Comments));
    Assert.True(_http.AllUsed);
  }

  [Fact]
  public async Task ListIssuesAsync_WhenTheIssueStateIsConfigured_ShouldAskForIt()
  {
    _http.Expect(HttpMethod.Get, $"{Repo}/issues?state=all&sort=created&direction=asc&per_page=100&page=1", HttpStatusCode.OK, "github/empty-page.json");

    Assert.Empty(await Tracker(new GitHubOptions { IssueState = "all" }).ListIssuesAsync("thermostat"));
    Assert.True(_http.AllUsed);
  }

  [Fact]
  public async Task ListIssuesAsync_WhenTheProjectIsAnotherPrefix_ShouldReturnNothingWithoutAsking()
  {
    Assert.Empty(await Tracker().ListIssuesAsync("ACME"));
    Assert.Empty(_http.Requests);
  }

  [Fact]
  public async Task GetIssueAsync_WhenItHasCriteriaUnderTheHeading_ShouldReadThemWithoutTheirMarkers()
  {
    _http.Expect(HttpMethod.Get, $"{Repo}/issues/42", HttpStatusCode.OK, "github/issue-42.json")
       .Expect(HttpMethod.Get, $"{Repo}/issues/42/comments?per_page=2&page=1", HttpStatusCode.OK, "github/issue-comments-page1.json")
       .Expect(HttpMethod.Get, $"{Repo}/issues/42/comments?per_page=2&page=2", HttpStatusCode.OK, "github/issue-comments-page2.json");

    var issue = await Tracker().GetIssueAsync("flow-42");

    Assert.Equal(("flow-42", "Night mode lowers the target temperature", "Feature"), (issue!.Key, issue.Summary, issue.IssueType));
    Assert.Equal(["Between 22:00 and 06:00 the target is 3 °C lower", "Outside those hours the set target applies"], issue.AcceptanceCriteria);
    Assert.Equal(3, issue.Comments.Count);
    Assert.True(_http.AllUsed);
  }

  [Fact]
  public async Task GetIssueAsync_WhenTheParentIsInAnotherRepository_ShouldNameItAndReadNumberedCriteria()
  {
    _http.Expect(HttpMethod.Get, $"{Repo}/issues/9", HttpStatusCode.OK, "github/issue-9.json")
       .Expect(HttpMethod.Get, $"{Repo}/issues/9/comments?per_page=2&page=1", HttpStatusCode.OK, "github/empty-page.json");

    var issue = await Tracker().GetIssueAsync("flow-9");

    Assert.Equal(("other-org/firmware#3", "closed"), (issue!.ParentKey, issue.Status));
    Assert.Equal(["The display does not flicker", "It still dims at night"], issue.AcceptanceCriteria);
  }

  [Fact]
  public async Task GetIssueAsync_WhenItIsAPullRequest_ShouldReturnNull()
  {
    _http.Expect(HttpMethod.Get, $"{Repo}/issues/43", HttpStatusCode.OK, "github/pull-request-43-as-issue.json");

    Assert.Null(await Tracker().GetIssueAsync("flow-43"));
  }

  [Theory]
  [InlineData("ACME-42")]
  [InlineData("flow-x")]
  public async Task GetIssueAsync_WhenTheKeyIsNotOneOfThisRepository_ShouldReturnNullWithoutAsking(string key)
  {
    Assert.Null(await Tracker().GetIssueAsync(key));
    Assert.Empty(_http.Requests);
  }

  [Fact]
  public async Task GetIssueAsync_WhenItDoesNotExist_ShouldReturnNull()
  {
    _http.Expect(HttpMethod.Get, $"{Repo}/issues/99", HttpStatusCode.NotFound, "github/error-404.json");

    Assert.Null(await Tracker().GetIssueAsync("flow-99"));
  }

  [Fact]
  public async Task AddCommentAsync_WhenTheIssueExists_ShouldPostTheBodyAndReadTheComment()
  {
    _http.Expect(HttpMethod.Post, $"{Repo}/issues/42/comments", HttpStatusCode.Created, "github/issue-comment-created.json");

    var comment = await Tracker().AddCommentAsync("flow-42", "Spec approved");

    Assert.Equal(("43", "svc-software-factory"), (comment.Id, comment.Author));
    Assert.Equal("Spec approved", Json(_http.Requests.Single().Body).GetProperty("body").GetString());
    Assert.Equal(("application/vnd.github+json", "2026-03-10"), (_http.Requests[0].Accept, _http.Requests[0].Headers["X-GitHub-Api-Version"]));
  }

  [Fact]
  public async Task AddCommentAsync_WhenTheKeyIsForeign_ShouldThrowKeyNotFound()
  {
    await Assert.ThrowsAsync<KeyNotFoundException>(() => Tracker().AddCommentAsync("ACME-1", "x"));
  }

  [Fact]
  public async Task GetIssueAsync_WhenItHasNoType_ShouldBeAnIssue()
  {
    _http.Expect(HttpMethod.Get, $"{Repo}/issues/12", HttpStatusCode.OK, "github/issue-12.json")
       .Expect(HttpMethod.Get, $"{Repo}/issues/12/comments?per_page=2&page=1", HttpStatusCode.OK, "github/empty-page.json");

    var issue = await Tracker().GetIssueAsync("flow-12");

    Assert.Equal((GitHubIssueTracker.DefaultType, null), (issue!.IssueType, issue.ParentKey));
    Assert.Empty(issue.AcceptanceCriteria);
  }

  [Fact]
  public async Task CreateSubTaskAsync_WhenTheParentExists_ShouldCreateASubIssueNamingTheParentsId()
  {
    _http.Expect(HttpMethod.Get, $"{Repo}/issues/12", HttpStatusCode.OK, "github/issue-12.json")
       .Expect(HttpMethod.Post, $"{Repo}/issues", HttpStatusCode.Created, "github/sub-issue-created.json");

    var subTask = await Tracker().CreateSubTaskAsync("flow-12", "Add the setback constant", "In Thermostat.cs");

    var sent = Json(_http.Requests[1].Body);
    Assert.Equal(("Add the setback constant", "In Thermostat.cs", 1L), (sent.GetProperty("title").GetString(), sent.GetProperty("body").GetString(), sent.GetProperty("parent_issue_id").GetInt64()));
    Assert.False(sent.TryGetProperty("type", out _));
    Assert.Equal(("flow-51", GitHubIssueTracker.SubTaskType, "flow-12"), (subTask.Key, subTask.IssueType, subTask.ParentKey));
  }

  [Fact]
  public async Task CreateSubTaskAsync_WhenTheParentDoesNotExist_ShouldThrowKeyNotFound()
  {
    _http.Expect(HttpMethod.Get, $"{Repo}/issues/99", HttpStatusCode.NotFound, "github/error-404.json");

    await Assert.ThrowsAsync<KeyNotFoundException>(() => Tracker().CreateSubTaskAsync("flow-99", "x", ""));
  }

  [Fact]
  public async Task CreateIssueAsync_WhenAFeatureTypeIsConfigured_ShouldCreateTheIssueWithIt()
  {
    _http.Expect(HttpMethod.Post, $"{Repo}/issues", HttpStatusCode.Created, "github/issue-created.json");

    var created = await Tracker(new GitHubOptions { IssueKeyPrefix = "flow", FeatureIssueType = "Feature" }).CreateIssueAsync("flow", "Frost protection", "Keep pipes from freezing.");

    var sent = Json(_http.Requests.Single().Body);
    Assert.Equal(("Frost protection", "Feature"), (sent.GetProperty("title").GetString(), sent.GetProperty("type").GetString()));
    Assert.False(sent.TryGetProperty("parent_issue_id", out _));
    Assert.Equal(("flow-50", "Feature", null), (created.Key, created.IssueType, created.ParentKey));
  }

  [Fact]
  public async Task CreateIssueAsync_WhenTheProjectIsNotThePrefix_ShouldRefuse()
  {
    await Assert.ThrowsAsync<ArgumentException>(() => Tracker().CreateIssueAsync("ACME", "x", ""));
    Assert.Empty(_http.Requests);
  }

  [Fact]
  public async Task CreateIssueAsync_WhenGitHubRefuses_ShouldThrowAConnectorError()
  {
    _http.Expect(HttpMethod.Post, $"{Repo}/issues", (HttpStatusCode)410, "github/error-404.json");

    var error = await Assert.ThrowsAsync<ConnectorException>(() => Tracker().CreateIssueAsync("flow", "x", ""));

    Assert.Contains("410", error.Message);
  }

  [Fact]
  public void AcceptanceCriteria_WhenTheHeadingIsMissing_ShouldBeEmpty()
  {
    Assert.Empty(GitHubIssueTracker.AcceptanceCriteria("- just a list\n# Other\n- item", "Acceptance criteria"));
  }

  private static JsonElement Json(string? body) => JsonDocument.Parse(body!).RootElement;
}
