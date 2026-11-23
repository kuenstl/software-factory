using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.Json;
using Factory.Connectors.GitHub;
using Factory.Connectors.Http;
using Factory.Core.Ports;
using Factory.Tests.Support;

namespace Factory.Tests.Connectors;

/// <summary>REQ-017: the GitHub clients against recorded responses (shapes from GitHub's OpenAPI description and GraphQL schema).</summary>
public sealed class GitHubClientTests
{
  private readonly RecordedHttp _http = new();

  private static GitHubOptions Options() => new()
  {
    Owner = "acme",
    Repository = "thermostat",
    Project = new GitHubProjectOptions { Number = 3, PickUp = ["Todo"] },
  };

  private HttpClient Client() => new(new GitHubHeadersHandler { InnerHandler = new BearerTokenHandler(new StaticSecrets(RecordedHttp.Token), "github-token") { InnerHandler = _http } })
  {
    BaseAddress = new Uri("https://api.github.com/"),
  };

  private static JsonElement Body(RecordedHttp.SentRequest request) => JsonDocument.Parse(request.Body!).RootElement;

  [Fact]
  public async Task ListIssuesAsync_WhenTheBoardHasCards_ShouldReturnOnlyOpenIssuesOfTheRepositoryInAPickUpColumn()
  {
    _http.Expect(HttpMethod.Post, "/graphql", HttpStatusCode.OK, "github/board-items.json");

    var issues = await new GitHubIssueTracker(Client(), Options()).ListIssuesAsync("ignored");

    var issue = Assert.Single(issues);
    Assert.Equal(("THERMOSTAT-101", "Night mode lowers the target temperature", "Todo"), (issue.Key, issue.Summary, issue.Status));
    Assert.Equal(["From 22:00 to 06:00 the target is 3 °C lower", "Day targets are unchanged"], issue.AcceptanceCriteria);
    var variables = Body(_http.Requests.Single()).GetProperty("variables");
    Assert.Equal(("acme", 3, "Status"), (variables.GetProperty("owner").GetString(), variables.GetProperty("number").GetInt32(), variables.GetProperty("field").GetString()));
    Assert.Equal("Bearer " + RecordedHttp.Token, _http.Requests.Single().Authorization);
  }

  [Fact]
  public async Task ListIssuesAsync_WhenGraphQlAnswersWithErrors_ShouldThrowAConnectorExceptionWithTheMessage()
  {
    _http.Expect(HttpMethod.Post, "/graphql", HttpStatusCode.OK, "github/graphql-error.json");

    var error = await Assert.ThrowsAsync<Factory.Core.Ports.ConnectorException>(() => new GitHubIssueTracker(Client(), Options()).ListIssuesAsync("x"));

    Assert.Contains("Could not resolve to a ProjectV2 with the number 99.", error.Message);
  }

  [Fact]
  public async Task GetIssueAsync_WhenItExists_ShouldReadTheIssueWithItsComments()
  {
    _http.Expect(HttpMethod.Get, "/repos/acme/thermostat/issues/101", HttpStatusCode.OK, "github/issue.json")
      .Expect(HttpMethod.Get, "/repos/acme/thermostat/issues/101/comments?per_page=100", HttpStatusCode.OK, "github/issue-comments.json");

    var issue = await new GitHubIssueTracker(Client(), Options()).GetIssueAsync("THERMOSTAT-101");

    Assert.Equal(["From 22:00 to 06:00 the target is 3 °C lower"], issue!.AcceptanceCriteria);
    Assert.Equal(("501", "dev", "Is 3 °C enough?"), (issue.Comments[0].Id, issue.Comments[0].Author, issue.Comments[0].Body));
    Assert.Equal("application/vnd.github+json", _http.Requests[0].Accept);
  }

  [Fact]
  public async Task GetIssueAsync_WhenTheNumberIsAPullRequest_ShouldBeNull()
  {
    _http.Expect(HttpMethod.Get, "/repos/acme/thermostat/issues/150", HttpStatusCode.OK, "github/issue-pull.json");

    Assert.Null(await new GitHubIssueTracker(Client(), Options()).GetIssueAsync("THERMOSTAT-150"));
  }

  [Theory]
  [InlineData("ACME-101")]
  [InlineData("THERMOSTAT-x")]
  [InlineData("THERMOSTAT-0")]
  public async Task GetIssueAsync_WhenTheKeyIsNotOfThisTracker_ShouldBeNullWithoutARequest(string key)
  {
    Assert.Null(await new GitHubIssueTracker(Client(), Options()).GetIssueAsync(key));
    Assert.Empty(_http.Requests);
  }

  [Fact]
  public async Task AddCommentAsync_WhenCalled_ShouldPostTheBodyAsAnIssueComment()
  {
    _http.Expect(HttpMethod.Post, "/repos/acme/thermostat/issues/101/comments", HttpStatusCode.Created, "github/comment-created.json");

    var comment = await new GitHubIssueTracker(Client(), Options()).AddCommentAsync("THERMOSTAT-101", "Spec approved");

    Assert.Equal("""{"body":"Spec approved"}""", _http.Requests.Single().Body);
    Assert.Equal("502", comment.Id);
  }

  [Fact]
  public async Task CreateSubTaskAsync_WhenCalled_ShouldCreateASubIssueOfTheTicketAndPutItOnTheBoard()
  {
    _http.Expect(HttpMethod.Get, "/repos/acme/thermostat/issues/101", HttpStatusCode.OK, "github/issue.json")
      .Expect(HttpMethod.Post, "/repos/acme/thermostat/issues", HttpStatusCode.Created, "github/issue-created.json")
      .Expect(HttpMethod.Post, "/graphql", HttpStatusCode.OK, "github/board-field.json")
      .Expect(HttpMethod.Post, "/graphql", HttpStatusCode.OK, "github/board-added.json");

    var created = await new GitHubIssueTracker(Client(), Options()).CreateSubTaskAsync("THERMOSTAT-101", "The target is lowered at night", "Rule 1");

    Assert.Equal(("THERMOSTAT-201", "THERMOSTAT-101"), (created.Key, created.ParentKey));
    Assert.Equal("""{"title":"The target is lowered at night","body":"Rule 1","parent_issue_id":1001}""", _http.Requests[1].Body);
    var added = Body(_http.Requests[3]).GetProperty("variables");
    Assert.Equal(("PVT_kwDOA", "I_kwDOA201"), (added.GetProperty("project").GetString(), added.GetProperty("content").GetString()));
    Assert.True(_http.AllUsed);
  }

  [Fact]
  public async Task MoveAsync_WhenTheCardIsOnTheBoard_ShouldSetItsStatusToTheConfiguredColumn()
  {
    _http.Expect(HttpMethod.Post, "/graphql", HttpStatusCode.OK, "github/board-field.json")
      .Expect(HttpMethod.Post, "/graphql", HttpStatusCode.OK, "github/board-items.json")
      .Expect(HttpMethod.Post, "/graphql", HttpStatusCode.OK, "github/board-moved.json");

    var column = await new GitHubProjectBoard(Client(), Options()).MoveAsync("THERMOSTAT-101", BoardStage.InReview);

    Assert.Equal("In review", column);
    var move = Body(_http.Requests[2]).GetProperty("variables");
    Assert.Equal(("PVT_kwDOA", "PVTI_101", "PVTSSF_status", "98236657"), (move.GetProperty("project").GetString(), move.GetProperty("item").GetString(), move.GetProperty("field").GetString(), move.GetProperty("option").GetString()));
  }

  [Fact]
  public async Task MoveAsync_WhenNoColumnIsConfigured_ShouldNotCallGitHub()
  {
    var options = Options();
    options.Project.Refined = "";

    Assert.Null(await new GitHubProjectBoard(Client(), options).MoveAsync("THERMOSTAT-101", BoardStage.Refined));
    Assert.Empty(_http.Requests);
  }

  [Fact]
  public async Task ListPullRequestsAsync_WhenOpen_ShouldMapNumberBranchesAndAuthor()
  {
    _http.Expect(HttpMethod.Get, "/repos/acme/thermostat/pulls?state=open&sort=created&direction=desc&per_page=100", HttpStatusCode.OK, "github/pulls.json");

    var pull = Assert.Single(await new GitHubSourceControl(Client(), Options(), new StaticSecrets("t")).ListPullRequestsAsync(new RepositoryRef("acme", "thermostat")));

    Assert.Equal((12, "factory/THERMOSTAT-101-3", "main", PullRequestState.Open, "factory-bot"), (pull.Id, pull.FromBranch, pull.ToBranch, pull.State, pull.Author));
  }

  [Fact]
  public async Task GetPullRequestAsync_WhenMerged_ShouldSayMerged()
  {
    _http.Expect(HttpMethod.Get, "/repos/acme/thermostat/pulls/11", HttpStatusCode.OK, "github/pull-merged.json");

    Assert.Equal(PullRequestState.Merged, (await new GitHubSourceControl(Client(), Options(), new StaticSecrets("t")).GetPullRequestAsync(new RepositoryRef("acme", "thermostat"), 11))!.State);
  }

  [Fact]
  public async Task CreatePullRequestAsync_WhenCalled_ShouldPostHeadBaseTitleAndBody()
  {
    _http.Expect(HttpMethod.Post, "/repos/acme/thermostat/pulls", HttpStatusCode.Created, "github/pull-created.json");

    var pull = await new GitHubSourceControl(Client(), Options(), new StaticSecrets("t")).CreatePullRequestAsync(new RepositoryRef("acme", "thermostat"), new NewPullRequest("T", "D", "factory/THERMOSTAT-101-4", "main"));

    Assert.Equal("""{"title":"T","body":"D","head":"factory/THERMOSTAT-101-4","base":"main"}""", _http.Requests.Single().Body);
    Assert.Equal(13, pull.Id);
  }

  [Fact]
  public async Task GetPullRequestDiffAsync_WhenCalled_ShouldAskForTheDiffMediaType()
  {
    _http.Expect(HttpMethod.Get, "/repos/acme/thermostat/pulls/12", HttpStatusCode.OK, "github/pulls.json", "application/vnd.github.diff");

    await new GitHubSourceControl(Client(), Options(), new StaticSecrets("t")).GetPullRequestDiffAsync(new RepositoryRef("acme", "thermostat"), 12);

    Assert.Equal("application/vnd.github.diff", _http.Requests.Single().Accept);
  }

  [Fact]
  public async Task AddPullRequestCommentAsync_WhenAnchored_ShouldCommentOnTheHeadCommitsRightSide()
  {
    _http.Expect(HttpMethod.Get, "/repos/acme/thermostat/pulls/13", HttpStatusCode.OK, "github/pull-created.json")
      .Expect(HttpMethod.Post, "/repos/acme/thermostat/pulls/13/comments", HttpStatusCode.Created, "github/review-comment.json");

    var comment = await new GitHubSourceControl(Client(), Options(), new StaticSecrets("t"))
      .AddPullRequestCommentAsync(new RepositoryRef("acme", "thermostat"), 13, "Major: night mode ends too early", new CommentAnchor("src/Acme.Thermostat/Thermostat.cs", 13));

    Assert.Equal("""{"body":"Major: night mode ends too early","commit_id":"6dcb09b5b57875f334f61aebed695e2e4193db5e","path":"src/Acme.Thermostat/Thermostat.cs","line":13,"side":"RIGHT"}""", _http.Requests[1].Body);
    Assert.Equal(new CommentAnchor("src/Acme.Thermostat/Thermostat.cs", 13), comment.Anchor);
  }

  [Fact]
  public async Task AddPullRequestCommentAsync_WhenNotAnchored_ShouldPostAConversationComment()
  {
    _http.Expect(HttpMethod.Post, "/repos/acme/thermostat/issues/13/comments", HttpStatusCode.Created, "github/comment-created.json");

    var comment = await new GitHubSourceControl(Client(), Options(), new StaticSecrets("t")).AddPullRequestCommentAsync(new RepositoryRef("acme", "thermostat"), 13, "Summary", null);

    Assert.Null(comment.Anchor);
  }

  [Fact]
  public async Task DispatchAsync_WhenCalled_ShouldAskForTheRunDetailsAndReturnTheRunId()
  {
    _http.Expect(HttpMethod.Post, "/repos/acme/thermostat/actions/workflows/factory-ai-run.yml/dispatches", HttpStatusCode.OK, "github/dispatched.json");

    var run = await new GitHubActionsClient(Client(), new HttpClient(), Options(), new StaticSecrets("t"))
      .DispatchAsync("factory-ai-run.yml", "main", new Dictionary<string, string> { ["run_id"] = "4", ["bundle_branch"] = "factory-bundles/run-4" });

    Assert.Equal("""{"ref":"main","inputs":{"run_id":"4","bundle_branch":"factory-bundles/run-4"},"return_run_details":true}""", _http.Requests.Single().Body);
    Assert.Equal((30433642L, "queued"), (run.Id, run.Status));
  }

  [Fact]
  public async Task GetRunAsync_WhenCompleted_ShouldReadStatusAndConclusion()
  {
    _http.Expect(HttpMethod.Get, "/repos/acme/thermostat/actions/runs/30433642", HttpStatusCode.OK, "github/run.json");

    var run = await new GitHubActionsClient(Client(), new HttpClient(), Options(), new StaticSecrets("t")).GetRunAsync(30433642);

    Assert.True(run!.Completed && run.Succeeded);
  }

  [Fact]
  public async Task DownloadArtifactAsync_WhenGitHubRedirects_ShouldFetchTheStorageUrlWithoutTheToken()
  {
    _http.Expect(HttpMethod.Get, "/repos/acme/thermostat/actions/runs/7/artifacts?name=factory-out", HttpStatusCode.OK, "github/artifacts.json");
    var redirecting = new Redirect(_http, "/repos/acme/thermostat/actions/artifacts/12/zip", new Uri("https://storage.example.test/a.zip?sig=abc"));
    var api = new HttpClient(new GitHubHeadersHandler { InnerHandler = new BearerTokenHandler(new StaticSecrets(RecordedHttp.Token), "github-token") { InnerHandler = redirecting } }) { BaseAddress = new Uri("https://api.github.com/") };
    var storage = new Storage(Zip(("patch.diff", "diff"), ("agent-exit-code", "0")));

    var files = await new GitHubActionsClient(api, new HttpClient(storage), Options(), new StaticSecrets("t")).DownloadArtifactAsync(7, "factory-out");

    Assert.Equal(["agent-exit-code", "patch.diff"], files.Keys.Order());
    Assert.Equal((new Uri("https://storage.example.test/a.zip?sig=abc"), (string?)null), (storage.Requested, storage.Authorization));
  }

  [Fact]
  public async Task Headers_WhenAnyRequestIsSent_ShouldCarryTheApiVersionAndAUserAgent()
  {
    var seen = new Capture();
    using var client = new HttpClient(new GitHubHeadersHandler { InnerHandler = seen });

    await client.GetAsync("https://api.github.com/zen");

    Assert.Equal(GitHubHeadersHandler.ApiVersion, seen.Request!.Headers.GetValues("X-GitHub-Api-Version").Single());
    Assert.Contains("SoftwareFactory", seen.Request.Headers.UserAgent.ToString());
  }

  [Theory]
  [InlineData("Owner", "")]
  [InlineData("GitUrl", "http://github.com")]
  public void Validate_WhenASettingIsMissingOrNotHttps_ShouldNameIt(string setting, string value)
  {
    var options = Options();
    if (setting == "Owner")
    {
      options.Owner = value;
    }
    else
    {
      options.GitUrl = value;
    }

    Assert.Contains($"Factory:GitHub:{setting}", Assert.Throws<InvalidOperationException>(options.Validate).Message);
  }

  private static byte[] Zip(params (string Name, string Text)[] files)
  {
    using var memory = new MemoryStream();
    using (var zip = new ZipArchive(memory, ZipArchiveMode.Create, leaveOpen: true))
    {
      foreach (var (name, text) in files)
      {
        using var writer = new StreamWriter(zip.CreateEntry(name).Open());
        writer.Write(text);
      }
    }

    return memory.ToArray();
  }

  /// <summary>Answers one path with a redirect and passes the rest on.</summary>
  private sealed class Redirect(HttpMessageHandler inner, string path, Uri location) : DelegatingHandler(inner)
  {
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
      request.RequestUri!.AbsolutePath == path
        ? Task.FromResult(new HttpResponseMessage(HttpStatusCode.Found) { Headers = { Location = location } })
        : base.SendAsync(request, cancellationToken);
  }

  private sealed class Storage(byte[] zip) : HttpMessageHandler
  {
    public Uri? Requested { get; private set; }

    public string? Authorization { get; private set; }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      (Requested, Authorization) = (request.RequestUri, request.Headers.Authorization?.ToString());
      return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(zip) });
    }
  }

  private sealed class Capture : HttpMessageHandler
  {
    public HttpRequestMessage? Request { get; private set; }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      Request = request;
      return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("ok", Encoding.UTF8) });
    }
  }
}
