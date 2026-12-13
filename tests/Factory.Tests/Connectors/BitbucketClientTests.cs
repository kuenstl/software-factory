using System.Net;
using System.Text.Json;
using Factory.Connectors.Bitbucket;
using Factory.Connectors.Git;
using Factory.Core.Ports;
using Factory.Tests.Support;

namespace Factory.Tests.Connectors;

/// <summary>REQ-015: one recorded-response test per Bitbucket call (endpoints in docs/api-notes/bitbucket.md).</summary>
public class BitbucketClientTests
{
  private const string Repo = "/rest/api/latest/projects/ACME/repos/thermostat";
  private static readonly RepositoryRef Acme = new("ACME", "thermostat");
  private readonly RecordedHttp _http = new();
  private readonly RecordingPusher _git = new();
  private readonly BitbucketClient _bitbucket;

  public BitbucketClientTests()
  {
    var options = new BitbucketOptions { BaseUrl = "https://bitbucket.example.test", PageSize = 2 };
    _bitbucket = new BitbucketClient(_http.Client("https://bitbucket.example.test/"), options, _git, new StaticSecrets(RecordedHttp.Token));
  }

  [Fact]
  public async Task ListBranchesAsync_WhenBranchesSpanTwoPages_ShouldReadAllInOrdinalOrder()
  {
    _http.Expect(HttpMethod.Get, $"{Repo}/branches?orderBy=ALPHABETICAL&start=0&limit=2", HttpStatusCode.OK, "bitbucket/branches-page1.json")
       .Expect(HttpMethod.Get, $"{Repo}/branches?orderBy=ALPHABETICAL&start=2&limit=2", HttpStatusCode.OK, "bitbucket/branches-page2.json");

    var branches = await _bitbucket.ListBranchesAsync(Acme);

    Assert.Equal(["Release", "factory/ACME-101-1", "main"], branches.Select(b => b.Name));
  }

  [Fact]
  public async Task ListPullRequestsAsync_WhenOpenPullRequestsExist_ShouldAskForOpenNewestFirstAndMapThem()
  {
    _http.Expect(HttpMethod.Get, $"{Repo}/pull-requests?state=OPEN&order=NEWEST&start=0&limit=2", HttpStatusCode.OK, "bitbucket/pull-requests.json");

    var pullRequests = await _bitbucket.ListPullRequestsAsync(Acme);

    Assert.Equal([8, 7], pullRequests.Select(p => p.Id));
    Assert.Equal(("factory/ACME-101-1", "main", PullRequestState.Open, "svc-software-factory"), (pullRequests[1].FromBranch, pullRequests[1].ToBranch, pullRequests[1].State, pullRequests[1].Author));
  }

  [Fact]
  public async Task GetPullRequestAsync_WhenItExists_ShouldMapCreatedDateFromEpochMilliseconds()
  {
    _http.Expect(HttpMethod.Get, $"{Repo}/pull-requests/7", HttpStatusCode.OK, "bitbucket/pull-request-7.json");

    var pullRequest = await _bitbucket.GetPullRequestAsync(Acme, 7);

    Assert.Equal(DateTimeOffset.FromUnixTimeMilliseconds(1797143468527), pullRequest!.Created);
  }

  [Fact]
  public async Task GetPullRequestAsync_WhenItDoesNotExist_ShouldReturnNull()
  {
    _http.Expect(HttpMethod.Get, $"{Repo}/pull-requests/99", HttpStatusCode.NotFound, "bitbucket/error-404.json");

    Assert.Null(await _bitbucket.GetPullRequestAsync(Acme, 99));
  }

  [Fact]
  public async Task CreatePullRequestAsync_WhenCalled_ShouldPostFullyQualifiedRefsOfTheRepository()
  {
    _http.Expect(HttpMethod.Post, $"{Repo}/pull-requests", HttpStatusCode.Created, "bitbucket/pull-request-created.json");

    var created = await _bitbucket.CreatePullRequestAsync(Acme, new NewPullRequest("ACME-101 night mode", "report", "factory/ACME-101-3", "main"));

    using var sent = JsonDocument.Parse(_http.Requests.Single().Body!);
    var from = sent.RootElement.GetProperty("fromRef");
    Assert.Equal(
      ("refs/heads/factory/ACME-101-3", "thermostat", "ACME", "refs/heads/main"),
      (from.GetProperty("id").GetString(), from.GetProperty("repository").GetProperty("slug").GetString(), from.GetProperty("repository").GetProperty("project").GetProperty("key").GetString(), sent.RootElement.GetProperty("toRef").GetProperty("id").GetString()));
    Assert.Equal(9, created.Id);
  }

  [Fact]
  public async Task CreatePullRequestAsync_WhenTheDescriptionIsTooLong_ShouldCutItAndSaySo()
  {
    var bitbucket = new BitbucketClient(_http.Client("https://bitbucket.example.test/"), new BitbucketOptions { BaseUrl = "https://bitbucket.example.test", MaxDescriptionLength = 200 }, _git, new StaticSecrets(RecordedHttp.Token));
    _http.Expect(HttpMethod.Post, $"{Repo}/pull-requests", HttpStatusCode.Created, "bitbucket/pull-request-created.json");

    await bitbucket.CreatePullRequestAsync(Acme, new NewPullRequest("ACME-101 night mode", new string('r', 500), "factory/ACME-101-3", "main"));

    using var sent = JsonDocument.Parse(_http.Requests.Single().Body!);
    var description = sent.RootElement.GetProperty("description").GetString()!;
    Assert.Equal(200, description.Length);
    Assert.StartsWith("rrr", description);
    Assert.EndsWith("the full run report is on the run's page in the factory.", description);
  }

  [Fact]
  public async Task CreatePullRequestAsync_WhenTheDescriptionFits_ShouldSendItUnchanged()
  {
    _http.Expect(HttpMethod.Post, $"{Repo}/pull-requests", HttpStatusCode.Created, "bitbucket/pull-request-created.json");

    await _bitbucket.CreatePullRequestAsync(Acme, new NewPullRequest("t", "short report", "factory/ACME-101-3", "main"));

    using var sent = JsonDocument.Parse(_http.Requests.Single().Body!);
    Assert.Equal("short report", sent.RootElement.GetProperty("description").GetString());
  }

  [Fact]
  public async Task CreatePullRequestAsync_WhenOneIsAlreadyOpen_ShouldThrowWithBitbucketsMessage()
  {
    _http.Expect(HttpMethod.Post, $"{Repo}/pull-requests", HttpStatusCode.Conflict, "bitbucket/error-409.json");

    var error = await Assert.ThrowsAsync<ConnectorException>(() => _bitbucket.CreatePullRequestAsync(Acme, new NewPullRequest("t", "d", "a", "main")));

    Assert.Contains("Only one pull request may be open", error.Message);
  }

  [Fact]
  public async Task GetPullRequestDiffAsync_WhenItExists_ShouldReturnTheRawDiff()
  {
    _http.Expect(HttpMethod.Get, $"{Repo}/pull-requests/7.diff", HttpStatusCode.OK, "bitbucket/pull-request-7.diff", "text/plain");

    var diff = await _bitbucket.GetPullRequestDiffAsync(Acme, 7);

    Assert.StartsWith("diff --git a/src/Acme.Thermostat/Thermostat.cs b/src/Acme.Thermostat/Thermostat.cs\nindex ", diff);
  }

  [Fact]
  public async Task GetPullRequestDiffAsync_WhenBitbucketNamesTheFilesSrcAndDst_ShouldGiveThemGitPrefixes()
  {
    _http.Expect(HttpMethod.Get, $"{Repo}/pull-requests/7.diff", HttpStatusCode.OK, "bitbucket/pull-request-7.diff", "text/plain");

    var diff = await _bitbucket.GetPullRequestDiffAsync(Acme, 7);

    Assert.Contains("\n--- a/src/Acme.Thermostat/Thermostat.cs\n+++ b/src/Acme.Thermostat/Thermostat.cs\n@@ ", diff);
    Assert.DoesNotContain("://", diff);
  }

  [Fact]
  public async Task GetPullRequestDiffAsync_WhenAHunkLineLooksLikeAFileHeader_ShouldLeaveItAlone()
  {
    const string diff = "diff --git src://a.txt dst://a.txt\n--- src://a.txt\n+++ dst://a.txt\n@@ -1 +1 @@\n--- src://x\n+++ dst://x\n";
    _http.ExpectBytes(HttpMethod.Get, $"{Repo}/pull-requests/7.diff", HttpStatusCode.OK, System.Text.Encoding.UTF8.GetBytes(diff), "text/plain");

    Assert.Equal("diff --git a/a.txt b/a.txt\n--- a/a.txt\n+++ b/a.txt\n@@ -1 +1 @@\n--- src://x\n+++ dst://x\n", await _bitbucket.GetPullRequestDiffAsync(Acme, 7));
  }

  [Fact]
  public async Task GetPullRequestDiffAsync_WhenItDoesNotExist_ShouldThrowKeyNotFound()
  {
    _http.Expect(HttpMethod.Get, $"{Repo}/pull-requests/99.diff", HttpStatusCode.NotFound, "bitbucket/error-404.json");

    await Assert.ThrowsAsync<KeyNotFoundException>(() => _bitbucket.GetPullRequestDiffAsync(Acme, 99));
  }

  [Fact]
  public async Task AddPullRequestCommentAsync_WhenAnchored_ShouldPostAnAddedLineOfTheNewFile()
  {
    _http.Expect(HttpMethod.Post, $"{Repo}/pull-requests/7/comments", HttpStatusCode.Created, "bitbucket/comment-created.json");

    var comment = await _bitbucket.AddPullRequestCommentAsync(Acme, 7, "Major: night window is not tested at 06:00", new CommentAnchor("src/Acme.Thermostat/Thermostat.cs", 10));

    Assert.Equal(
      """{"text":"Major: night window is not tested at 06:00","anchor":{"path":"src/Acme.Thermostat/Thermostat.cs","line":10,"lineType":"ADDED","fileType":"TO"}}""",
      _http.Requests.Single().Body);
    Assert.Equal((1L, new CommentAnchor("src/Acme.Thermostat/Thermostat.cs", 10)), (comment.Id, comment.Anchor));
  }

  [Fact]
  public async Task AddPullRequestCommentAsync_WhenAnchoredOnAContextLine_ShouldPostAContextLineOfTheNewFile()
  {
    _http.Expect(HttpMethod.Post, $"{Repo}/pull-requests/7/comments", HttpStatusCode.Created, "bitbucket/comment-context-created.json");

    await _bitbucket.AddPullRequestCommentAsync(Acme, 7, "Minor: unchanged guard", new CommentAnchor("src/Acme.Thermostat/Thermostat.cs", 8, CommentLineKind.Context));

    Assert.Equal(
      """{"text":"Minor: unchanged guard","anchor":{"path":"src/Acme.Thermostat/Thermostat.cs","line":8,"lineType":"CONTEXT","fileType":"TO"}}""",
      _http.Requests.Single().Body);
  }

  [Fact]
  public async Task AddPullRequestCommentAsync_WhenNotAnchored_ShouldPostOnlyTheText()
  {
    _http.Expect(HttpMethod.Post, $"{Repo}/pull-requests/7/comments", HttpStatusCode.Created, "bitbucket/comment-general-created.json");

    var comment = await _bitbucket.AddPullRequestCommentAsync(Acme, 7, "General remark", null);

    Assert.Equal("""{"text":"General remark"}""", _http.Requests.Single().Body);
    Assert.Equal((3L, "General remark"), (comment.Id, comment.Text));
  }

  [Fact]
  public async Task PushBranchAsync_WhenCalled_ShouldPushToTheDocumentedCloneUrlWithTheToken()
  {
    var branch = await _bitbucket.PushBranchAsync(Acme, "factory/ACME-101-1", "main", "patch", "ACME-101 night mode");

    Assert.Equal(
      ("https://bitbucket.example.test/scm/acme/thermostat.git", RecordedHttp.Token, "factory/ACME-101-1", "main", "abc123"),
      (_git.RemoteUrl, _git.Token, _git.Branch, _git.BaseBranch, branch.LatestCommit));
    Assert.Empty(_http.Requests);
  }

  [Fact]
  public async Task PushBranchAsync_WhenTheBaseCommitIsGiven_ShouldHandItToThePusher()
  {
    const string verified = "0123456789abcdef0123456789abcdef01234567";

    await _bitbucket.PushBranchAsync(Acme, "factory/ACME-101-1", "main", "patch", "ACME-101 night mode", verified);

    Assert.Equal(verified, _git.BaseCommit);
  }

  [Fact]
  public async Task AnyCall_WhenSent_ShouldCarryTheTokenAsBearerHeader()
  {
    _http.Expect(HttpMethod.Get, $"{Repo}/pull-requests/7", HttpStatusCode.OK, "bitbucket/pull-request-7.json");

    await _bitbucket.GetPullRequestAsync(Acme, 7);

    Assert.Equal($"Bearer {RecordedHttp.Token}", _http.Requests.Single().Authorization);
  }

  [Fact]
  public async Task CheckRepositoryAsync_WhenTheTokenMayReadTheRepository_ShouldNameIt()
  {
    _http.Expect(HttpMethod.Get, "/rest/api/latest/projects/ACME/repos/thermostat", HttpStatusCode.OK, "bitbucket/repository.json");

    Assert.Equal("repository ACME/thermostat can be read", await _bitbucket.CheckRepositoryAsync(Acme));
  }

  [Fact]
  public async Task CheckRepositoryAsync_WhenTheRepositoryDoesNotExist_ShouldSayWhich()
  {
    _http.Expect(HttpMethod.Get, "/rest/api/latest/projects/ACME/repos/thermostat", HttpStatusCode.NotFound, "bitbucket/error-404-repository.json");

    var error = await Assert.ThrowsAsync<KeyNotFoundException>(() => _bitbucket.CheckRepositoryAsync(Acme));

    Assert.Equal("Repository ACME/thermostat does not exist", error.Message);
  }
}
