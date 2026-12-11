using System.Net;
using System.Text;
using Factory.Connectors.GitHub;
using Factory.Core.Ports;
using Factory.Tests.Support;

namespace Factory.Tests.Connectors;

/// <summary>REQ-032: one recorded-response test per GitHub call (endpoints in docs/api-notes/github.md).</summary>
public class GitHubClientTests
{
  private const string Repo = "/repos/acme/thermostat";
  private static readonly RepositoryRef Acme = new("acme", "thermostat");
  private readonly RecordedHttp _http = new();
  private readonly RecordingPusher _git = new();
  private readonly GitHubClient _github;

  public GitHubClientTests()
  {
    var options = new GitHubOptions { PageSize = 2 };
    _github = new GitHubClient(_http.Client("https://api.github.com/"), options, _git, new StaticSecrets(RecordedHttp.Token));
  }

  [Fact]
  public async Task ListBranchesAsync_WhenBranchesSpanTwoPages_ShouldReadAllInOrdinalOrder()
  {
    _http.Expect(HttpMethod.Get, $"{Repo}/branches?per_page=2&page=1", HttpStatusCode.OK, "github/branches-page1.json")
       .Expect(HttpMethod.Get, $"{Repo}/branches?per_page=2&page=2", HttpStatusCode.OK, "github/branches-page2.json");

    var branches = await _github.ListBranchesAsync(Acme);

    Assert.Equal(["Release", "factory/ACME-101-1", "main"], branches.Select(b => b.Name));
    Assert.Equal("8d51122def5632836d1cb1026e879069e10a1e13", branches[2].LatestCommit);
  }

  [Fact]
  public async Task ListPullRequestsAsync_WhenOpenPullRequestsExist_ShouldAskForOpenNewestFirstAndMapThem()
  {
    _http.Expect(HttpMethod.Get, $"{Repo}/pulls?state=open&sort=created&direction=desc&per_page=2&page=1", HttpStatusCode.OK, "github/pulls.json")
       .Expect(HttpMethod.Get, $"{Repo}/pulls?state=open&sort=created&direction=desc&per_page=2&page=2", HttpStatusCode.OK, "github/empty-page.json");

    var pullRequests = await _github.ListPullRequestsAsync(Acme);

    Assert.Equal([8, 7], pullRequests.Select(p => p.Id));
    Assert.Equal(("factory/ACME-101-1", "main", PullRequestState.Open, "svc-software-factory"), (pullRequests[1].FromBranch, pullRequests[1].ToBranch, pullRequests[1].State, pullRequests[1].Author));
  }

  [Fact]
  public async Task GetPullRequestAsync_WhenItExists_ShouldMapNumberBodyAndCreatedAt()
  {
    _http.Expect(HttpMethod.Get, $"{Repo}/pulls/7", HttpStatusCode.OK, "github/pull-request-7.json");

    var pullRequest = await _github.GetPullRequestAsync(Acme, 7);

    Assert.Equal((7, "Run report of ACME-101", new DateTimeOffset(2025, 11, 19, 20, 0, 0, TimeSpan.Zero)), (pullRequest!.Id, pullRequest.Description, pullRequest.Created));
  }

  [Fact]
  public async Task GetPullRequestAsync_WhenClosedWithAMergeTime_ShouldBeMerged()
  {
    _http.Expect(HttpMethod.Get, $"{Repo}/pulls/5", HttpStatusCode.OK, "github/pull-request-5-merged.json");

    Assert.Equal(PullRequestState.Merged, (await _github.GetPullRequestAsync(Acme, 5))!.State);
  }

  [Fact]
  public async Task GetPullRequestAsync_WhenItDoesNotExist_ShouldReturnNull()
  {
    _http.Expect(HttpMethod.Get, $"{Repo}/pulls/99", HttpStatusCode.NotFound, "github/error-404.json");

    Assert.Null(await _github.GetPullRequestAsync(Acme, 99));
  }

  [Fact]
  public async Task CreatePullRequestAsync_WhenCalled_ShouldPostHeadAndBaseBranchNames()
  {
    _http.Expect(HttpMethod.Post, $"{Repo}/pulls", HttpStatusCode.Created, "github/pull-request-created.json");

    var created = await _github.CreatePullRequestAsync(Acme, new NewPullRequest("ACME-101 night mode", "report", "factory/ACME-101-3", "main"));

    Assert.Equal("""{"title":"ACME-101 night mode","body":"report","head":"factory/ACME-101-3","base":"main"}""", _http.Requests.Single().Body);
    Assert.Equal((9, "factory/ACME-101-3"), (created.Id, created.FromBranch));
  }

  [Fact]
  public async Task CreatePullRequestAsync_WhenOneIsAlreadyOpen_ShouldThrowWithGitHubsMessages()
  {
    _http.Expect(HttpMethod.Post, $"{Repo}/pulls", HttpStatusCode.UnprocessableEntity, "github/error-422.json");

    var error = await Assert.ThrowsAsync<ConnectorException>(() => _github.CreatePullRequestAsync(Acme, new NewPullRequest("t", "d", "a", "main")));

    Assert.Contains("Validation Failed; A pull request already exists", error.Message);
  }

  [Fact]
  public async Task GetPullRequestDiffAsync_WhenItExists_ShouldAskForTheDiffMediaType()
  {
    _http.Expect(HttpMethod.Get, $"{Repo}/pulls/7", HttpStatusCode.OK, "github/pull-request-7.diff", "application/vnd.github.diff");

    var diff = await _github.GetPullRequestDiffAsync(Acme, 7);

    Assert.StartsWith("diff --git a/src/Acme.Thermostat/Thermostat.cs", diff);
    Assert.Equal("application/vnd.github.diff", _http.Requests.Single().Accept);
  }

  [Fact]
  public async Task GetPullRequestDiffAsync_WhenItDoesNotExist_ShouldThrowKeyNotFound()
  {
    _http.Expect(HttpMethod.Get, $"{Repo}/pulls/99", HttpStatusCode.NotFound, "github/error-404.json");

    await Assert.ThrowsAsync<KeyNotFoundException>(() => _github.GetPullRequestDiffAsync(Acme, 99));
  }

  [Fact]
  public async Task AddPullRequestCommentAsync_WhenAnchored_ShouldPostAReviewCommentOnTheRightSideOfTheHeadCommit()
  {
    _http.Expect(HttpMethod.Get, $"{Repo}/pulls/7", HttpStatusCode.OK, "github/pull-request-7.json")
       .Expect(HttpMethod.Post, $"{Repo}/pulls/7/comments", HttpStatusCode.Created, "github/review-comment-created.json");

    var comment = await _github.AddPullRequestCommentAsync(Acme, 7, "Major: night window is not tested at 06:00", new CommentAnchor("src/Acme.Thermostat/Thermostat.cs", 10));

    Assert.Equal(
      """{"body":"Major: night window is not tested at 06:00","commit_id":"babecafebabecafebabecafebabecafebabecafe","path":"src/Acme.Thermostat/Thermostat.cs","line":10,"side":"RIGHT"}""",
      _http.Requests[1].Body);
    Assert.Equal((42L, "svc-software-factory", new CommentAnchor("src/Acme.Thermostat/Thermostat.cs", 10)), (comment.Id, comment.Author, comment.Anchor));
  }

  [Fact]
  public async Task AddPullRequestCommentAsync_WhenAnchoredOnAMissingPullRequest_ShouldThrowKeyNotFound()
  {
    _http.Expect(HttpMethod.Get, $"{Repo}/pulls/99", HttpStatusCode.NotFound, "github/error-404.json");

    await Assert.ThrowsAsync<KeyNotFoundException>(() => _github.AddPullRequestCommentAsync(Acme, 99, "x", new CommentAnchor("README.md", 1)));
  }

  [Fact]
  public async Task AddPullRequestCommentAsync_WhenNotAnchored_ShouldPostAnIssueComment()
  {
    _http.Expect(HttpMethod.Post, $"{Repo}/issues/7/comments", HttpStatusCode.Created, "github/issue-comment-created.json");

    var comment = await _github.AddPullRequestCommentAsync(Acme, 7, "General remark", null);

    Assert.Equal("""{"body":"General remark"}""", _http.Requests.Single().Body);
    Assert.Equal((43L, null), (comment.Id, comment.Anchor));
  }

  [Fact]
  public async Task PushBranchAsync_WhenCalled_ShouldPushToTheCloneUrlWithTheToken()
  {
    var branch = await _github.PushBranchAsync(Acme, "factory/ACME-101-1", "main", "patch", "ACME-101 night mode", "0123456789abcdef0123456789abcdef01234567");

    Assert.Equal(
      ("https://github.com/acme/thermostat.git", RecordedHttp.Token, "factory/ACME-101-1", "main", "0123456789abcdef0123456789abcdef01234567", "abc123"),
      (_git.RemoteUrl, _git.Token, _git.Branch, _git.BaseBranch, _git.BaseCommit, branch.LatestCommit));
    Assert.Empty(_http.Requests);
  }

  [Fact]
  public void CloneUrl_WhenEnterpriseServer_ShouldUseTheConfiguredGitUrl()
  {
    var options = new GitHubOptions { BaseUrl = "https://github.example.test/api/v3", GitUrl = "https://github.example.test/" };
    var github = new GitHubClient(new HttpClient(), options, _git, new StaticSecrets("t"));

    Assert.Equal("https://github.example.test/acme/thermostat.git", github.CloneUrl(Acme));
  }

  [Fact]
  public async Task AnyCall_WhenSent_ShouldCarryTheBearerTokenUserAgentAndApiVersion()
  {
    _http.Expect(HttpMethod.Get, $"{Repo}/pulls/7", HttpStatusCode.OK, "github/pull-request-7.json");

    await _github.GetPullRequestAsync(Acme, 7);

    var request = _http.Requests.Single();
    Assert.Equal(
      ($"Bearer {RecordedHttp.Token}", "application/vnd.github+json", "software-factory", "2026-03-10"),
      (request.Authorization, request.Accept, request.Headers["User-Agent"], request.Headers["X-GitHub-Api-Version"]));
  }

  [Fact]
  public void GitAuthorization_WhenGivenAToken_ShouldSendItAsPasswordOfBasicAuth()
  {
    var header = new GitHubOptions().GitAuthorization("ghp_example");

    Assert.Equal("Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes("x-access-token:ghp_example")), header);
  }

  [Theory]
  [InlineData("http://github.example.test")]
  [InlineData("github.example.test")]
  public void GitUri_WhenNotHttps_ShouldRefuse(string url)
  {
    var error = Assert.Throws<InvalidOperationException>(() => new GitHubOptions { GitUrl = url }.GitUri());

    Assert.Contains("Factory:GitHub:GitUrl must be an absolute https:// URL", error.Message);
  }
}
