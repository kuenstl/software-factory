using System.Net;
using Factory.Connectors.GitHub;
using Factory.Core.Ports;
using Factory.Tests.Support;

namespace Factory.Tests.Connectors;

/// <summary>REQ-037: GitHub issues as refinement context, one recorded-response test per call (docs/api-notes/github.md).</summary>
public class GitHubIssuesClientTests
{
  private const string Repo = "/repos/acme/thermostat";
  private static readonly RepositoryRef Acme = new("acme", "thermostat");
  private readonly RecordedHttp _http = new();
  private readonly GitHubIssuesClient _issues;

  public GitHubIssuesClientTests()
  {
    _issues = new GitHubIssuesClient(_http.Client("https://api.github.com/"), new GitHubOptions { PageSize = 2 });
  }

  [Fact]
  public async Task GetIssueAsync_WhenCommentsSpanTwoPages_ShouldReadTheIssueAndAllComments()
  {
    _http.Expect(HttpMethod.Get, $"{Repo}/issues/12", HttpStatusCode.OK, "github/issue-12.json")
       .Expect(HttpMethod.Get, $"{Repo}/issues/12/comments?per_page=2&page=1", HttpStatusCode.OK, "github/issue-comments-page1.json")
       .Expect(HttpMethod.Get, $"{Repo}/issues/12/comments?per_page=2&page=2", HttpStatusCode.OK, "github/issue-comments-page2.json");

    var issue = await _issues.GetIssueAsync(Acme, 12);

    Assert.Equal((12, "Show night mode in the app", "open"), (issue!.Number, issue.Title, issue.State));
    Assert.Equal(["lena", "octocat", ""], issue.Comments.Select(c => c.Author));
    Assert.Equal("Done in the firmware.", issue.Comments[2].Body);
    Assert.True(_http.AllUsed);
  }

  [Fact]
  public async Task GetIssueAsync_WhenItIsAPullRequestWithoutBody_ShouldReadItWithAnEmptyBody()
  {
    _http.Expect(HttpMethod.Get, $"{Repo}/issues/13", HttpStatusCode.OK, "github/issue-13-pull-request.json")
       .Expect(HttpMethod.Get, $"{Repo}/issues/13/comments?per_page=2&page=1", HttpStatusCode.OK, "github/empty-page.json");

    var issue = await _issues.GetIssueAsync(Acme, 13);

    Assert.Equal(("", "closed"), (issue!.Body, issue.State));
  }

  [Fact]
  public async Task GetIssueAsync_WhenItDoesNotExist_ShouldReturnNull()
  {
    _http.Expect(HttpMethod.Get, $"{Repo}/issues/99", HttpStatusCode.NotFound, "github/error-404.json");

    Assert.Null(await _issues.GetIssueAsync(Acme, 99));
  }

  [Fact]
  public async Task GetIssueAsync_WhenSent_ShouldCarryTheGitHubHeaders()
  {
    _http.Expect(HttpMethod.Get, $"{Repo}/issues/12", HttpStatusCode.OK, "github/issue-12.json")
       .Expect(HttpMethod.Get, $"{Repo}/issues/12/comments?per_page=2&page=1", HttpStatusCode.OK, "github/empty-page.json");

    await _issues.GetIssueAsync(Acme, 12);

    Assert.All(_http.Requests, r => Assert.Equal(("application/vnd.github+json", "2026-03-10"), (r.Accept, r.Headers["X-GitHub-Api-Version"])));
  }
}
