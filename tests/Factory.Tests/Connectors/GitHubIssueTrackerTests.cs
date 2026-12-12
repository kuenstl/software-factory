using System.Net;
using System.Text.Json;
using Factory.Connectors.GitHub;
using Factory.Core.Ports;
using Factory.Tests.Support;

namespace Factory.Tests.Connectors;

/// <summary>REQ-039: GitHub Issues as the issue tracker, one recorded-response test per call (docs/api-notes/github.md).</summary>
public class GitHubIssueTrackerTests
{
  private const string Repo = "/repos/acme/webshop";
  private readonly RecordedHttp _http = new();
  private readonly GitHubIssueTracker _tracker;

  public GitHubIssueTrackerTests()
  {
    _tracker = new GitHubIssueTracker(_http.Client("https://api.github.com/"), new GitHubOptions { PageSize = 3 }, new RepositoryRef("acme", "webshop"));
  }

  [Fact]
  public async Task ListIssuesAsync_WhenTwoPagesHoldIssuesAndAPullRequest_ShouldReadTheIssuesOnlyWithTypesAndParents()
  {
    _http.Expect(HttpMethod.Get, $"{Repo}/issues?state=all&sort=created&direction=asc&per_page=3&page=1", HttpStatusCode.OK, "github/tracker-issues-page1.json")
       .Expect(HttpMethod.Get, $"{Repo}/issues?state=all&sort=created&direction=asc&per_page=3&page=2", HttpStatusCode.OK, "github/tracker-issues-page2.json");

    var issues = await _tracker.ListIssuesAsync("acme/webshop");

    Assert.Equal(
      [("WEBSHOP-1", "Feature", "open", null), ("WEBSHOP-2", "Bug", "closed", null), ("WEBSHOP-4", GitHubIssueTracker.SubTaskType, "open", "WEBSHOP-1")],
      issues.Select(i => (i.Key, i.IssueType, i.Status, i.ParentKey)));
    Assert.Equal("", issues[1].Description);
    Assert.All(issues, i => Assert.Empty(i.Comments));
    Assert.True(_http.AllUsed);
  }

  [Fact]
  public async Task ListIssuesAsync_WhenTheProjectIsAnotherRepository_ShouldReturnNothingWithoutAsking()
  {
    Assert.Empty(await _tracker.ListIssuesAsync("acme/thermostat"));
    Assert.Empty(_http.Requests);
  }

  [Fact]
  public async Task GetIssueAsync_WhenItExists_ShouldReadItWithItsComments()
  {
    _http.Expect(HttpMethod.Get, $"{Repo}/issues/1", HttpStatusCode.OK, "github/tracker-issue-1.json")
       .Expect(HttpMethod.Get, $"{Repo}/issues/1/comments?per_page=3&page=1", HttpStatusCode.OK, "github/issue-comments-page1.json");

    var issue = await _tracker.GetIssueAsync("WEBSHOP-1");

    Assert.Equal(("Show night mode in the app", "A moon icon at night."), (issue!.Summary, issue.Description));
    Assert.Equal(["lena", "octocat"], issue.Comments.Select(c => c.Author));
  }

  [Fact]
  public async Task GetIssueAsync_WhenTheBodyHasAnAcceptanceCriteriaHeading_ShouldReadItsListItemsAsCriteria()
  {
    // REQ-039 AC4: GitHub has no field for them; the list under the heading stands in.
    _http.Expect(HttpMethod.Get, $"{Repo}/issues/5", HttpStatusCode.OK, "github/tracker-issue-5-criteria.json")
       .Expect(HttpMethod.Get, $"{Repo}/issues/5/comments?per_page=3&page=1", HttpStatusCode.OK, "github/issue-comments-page1.json");

    var issue = await _tracker.GetIssueAsync("WEBSHOP-5");

    Assert.Equal(["A long press locks the buttons", "Unlocking needs another long press", "The display shows a lock"], issue!.AcceptanceCriteria);
  }

  [Theory]
  [InlineData("Intro\n\n### Acceptance Criteria:\n- one\n- two", "Acceptance criteria", new[] { "one", "two" })]
  [InlineData("## Done when\n- it works", "Done when", new[] { "it works" })]
  [InlineData("- outside any heading\n## Acceptance criteria\n\nplain text, no list", "Acceptance criteria", new string[0])]
  public void AcceptanceCriteria_WhenGivenABody_ShouldTakeTheListItemsUnderTheHeadingOnly(string body, string heading, string[] criteria) =>
    Assert.Equal(criteria, GitHubIssueTracker.AcceptanceCriteria(body, heading));

  [Theory]
  [InlineData("ACME-1")]
  [InlineData("WEBSHOP-x")]
  [InlineData("WEBSHOP-0")]
  public async Task GetIssueAsync_WhenTheKeyIsNotOneOfThisRepository_ShouldReturnNullWithoutAsking(string key)
  {
    Assert.Null(await _tracker.GetIssueAsync(key));
    Assert.Empty(_http.Requests);
  }

  [Fact]
  public async Task GetIssueAsync_WhenTheNumberIsAPullRequest_ShouldReturnNull()
  {
    _http.Expect(HttpMethod.Get, $"{Repo}/issues/3", HttpStatusCode.OK, "github/tracker-issue-3-pull-request.json");

    Assert.Null(await _tracker.GetIssueAsync("WEBSHOP-3"));
  }

  [Fact]
  public async Task GetIssueAsync_WhenItDoesNotExist_ShouldReturnNull()
  {
    _http.Expect(HttpMethod.Get, $"{Repo}/issues/99", HttpStatusCode.NotFound, "github/error-404.json");

    Assert.Null(await _tracker.GetIssueAsync("WEBSHOP-99"));
  }

  [Fact]
  public async Task AddCommentAsync_WhenTheIssueExists_ShouldPostTheBody()
  {
    _http.Expect(HttpMethod.Post, $"{Repo}/issues/1/comments", HttpStatusCode.Created, "github/issue-comment-created.json");

    var comment = await _tracker.AddCommentAsync("WEBSHOP-1", "Spec approved");

    Assert.Equal("Spec approved", JsonDocument.Parse(_http.Requests[0].Body!).RootElement.GetProperty("body").GetString());
    Assert.False(string.IsNullOrEmpty(comment.Id));
  }

  [Fact]
  public async Task AddCommentAsync_WhenTheIssueDoesNotExist_ShouldThrowKeyNotFound()
  {
    _http.Expect(HttpMethod.Post, $"{Repo}/issues/99/comments", HttpStatusCode.NotFound, "github/error-404.json");

    await Assert.ThrowsAsync<KeyNotFoundException>(() => _tracker.AddCommentAsync("WEBSHOP-99", "x"));
    await Assert.ThrowsAsync<KeyNotFoundException>(() => _tracker.AddCommentAsync("ACME-1", "x"));
  }

  [Fact]
  public async Task CreateSubTaskAsync_WhenTheParentExists_ShouldCreateASubIssueWithTheParentsId()
  {
    _http.Expect(HttpMethod.Get, $"{Repo}/issues/1", HttpStatusCode.OK, "github/tracker-issue-1.json")
       .Expect(HttpMethod.Post, $"{Repo}/issues", HttpStatusCode.Created, "github/tracker-sub-issue-created.json");

    var subTask = await _tracker.CreateSubTaskAsync("WEBSHOP-1", "Add setback constant", "");

    var body = JsonDocument.Parse(_http.Requests[1].Body!).RootElement;
    Assert.Equal(("Add setback constant", 9001), (body.GetProperty("title").GetString(), body.GetProperty("parent_issue_id").GetInt64()));
    Assert.Equal(("WEBSHOP-11", "WEBSHOP-1", GitHubIssueTracker.SubTaskType), (subTask.Key, subTask.ParentKey, subTask.IssueType));
  }

  [Fact]
  public async Task CreateSubTaskAsync_WhenTheParentDoesNotExist_ShouldThrowKeyNotFound()
  {
    _http.Expect(HttpMethod.Get, $"{Repo}/issues/99", HttpStatusCode.NotFound, "github/error-404.json");

    await Assert.ThrowsAsync<KeyNotFoundException>(() => _tracker.CreateSubTaskAsync("WEBSHOP-99", "x", ""));
  }

  [Fact]
  public async Task CreateIssueAsync_WhenTheProjectIsThisRepository_ShouldCreateAnIssueWithoutAParent()
  {
    _http.Expect(HttpMethod.Post, $"{Repo}/issues", HttpStatusCode.Created, "github/tracker-issue-created.json");

    var created = await _tracker.CreateIssueAsync("acme/webshop", new NewIssue("Frost protection", "Keep pipes from freezing."));

    var body = JsonDocument.Parse(_http.Requests[0].Body!).RootElement;
    Assert.False(body.TryGetProperty("parent_issue_id", out _));
    Assert.Equal(("WEBSHOP-10", null), (created.Key, created.ParentKey));
  }

  [Fact]
  public async Task CreateIssueAsync_WhenTheProjectIsAnotherRepository_ShouldRefuse()
  {
    await Assert.ThrowsAsync<ArgumentException>(() => _tracker.CreateIssueAsync("acme/thermostat", new NewIssue("x", "")));
  }

  [Theory]
  [InlineData(null, "web-shop.v2", "WEBSHOPV2")]
  [InlineData("", "2048", "GH2048")]
  [InlineData(" SHOP ", "webshop", "SHOP")]
  public void PrefixFor_WhenGivenARepository_ShouldBeAKeyPrefix(string? configured, string repository, string prefix) =>
    Assert.Equal(prefix, GitHubIssueTracker.PrefixFor(configured, repository));

  [Fact]
  public void WebUrl_WhenTheKeyHasTheRepositorysPrefix_ShouldBeTheIssuesPage()
  {
    // REQ-002 AC28: the page the REST API gives as html_url.
    Assert.Equal("https://github.com/acme/webshop/issues/42", _tracker.WebUrl("WEBSHOP-42")?.AbsoluteUri);
  }

  [Fact]
  public void WebUrl_WhenTheKeyHasAnotherPrefix_ShouldBeNull()
  {
    Assert.Null(_tracker.WebUrl("ACME-42"));
  }

  [Fact]
  public void WebUrl_WhenGitHubIsAnEnterpriseServer_ShouldUseItsAddress()
  {
    var tracker = new GitHubIssueTracker(_http.Client("https://github.example.test/api/v3/"), new GitHubOptions { GitUrl = "https://github.example.test" }, new RepositoryRef("acme", "webshop"));

    Assert.Equal("https://github.example.test/acme/webshop/issues/7", tracker.WebUrl("WEBSHOP-7")?.AbsoluteUri);
  }
}
