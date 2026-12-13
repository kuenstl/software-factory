using System.Net;
using System.Text.Json;
using Factory.Connectors.Bitbucket;
using Factory.Connectors.Git;
using Factory.Connectors.Http;
using Factory.Connectors.Jira;
using Factory.Connectors.TeamCity;
using Factory.Core.Ports;
using Factory.Core.Secrets;
using Factory.Executors.Fake;
using Factory.Tests.Support;
using Factory.Web.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Reqnroll;

namespace Factory.Tests.Acceptance.Steps;

/// <summary>Step bindings of Connectors.feature (REQ-015). One instance per scenario.</summary>
[Binding]
public sealed class ConnectorSteps : IDisposable
{
  private const string PushToken = "t";  // deliberately short: masking must not change how a refusal is recognised
  private static readonly RepositoryRef Acme = new("ACME", "thermostat");
  private readonly RecordedHttp _http = new();
  private readonly TempDirectory _temp = new();
  private readonly GitCliPusher _pusher = new(new BitbucketOptions());
  private string _remote = "";
  private IReadOnlyList<Issue> _issues = [];
  private IReadOnlyList<BuildArtifact> _artifacts = [];
  private Exception? _error;
  private PullRequestComment? _comment;
  private string _diff = "";
  private string _jiraUrl = "https://jira.example.test";

  [Given("Jira answers the project search with two pages of recorded results")]
  public void GivenJiraAnswersWithTwoPages()
  {
    const string query = "jql=project%20%3D%20%22ACME%22%20ORDER%20BY%20key%20ASC";
    const string fields = "fields=summary,description,status,issuetype,parent";
    _http.Expect(HttpMethod.Get, $"/rest/api/2/search?{query}&startAt=0&maxResults=2&{fields}", HttpStatusCode.OK, "jira/search-page1.json")
       .Expect(HttpMethod.Get, $"/rest/api/2/search?{query}&startAt=2&maxResults=2&{fields}", HttpStatusCode.OK, "jira/search-page2.json");
  }

  [When("the factory lists the issues of project {word}")]
  public async Task WhenTheFactoryListsTheIssues(string project) =>
    _issues = await new JiraClient(_http.Client("https://jira.example.test/"), new JiraOptions { PageSize = 2 }).ListIssuesAsync(project);

  [Then(@"^it gets (ACME-\d+), (ACME-\d+), (ACME-\d+) in key order$")]
  public void ThenItGetsInKeyOrder(string a, string b, string c) => Assert.Equal([a, b, c], _issues.Select(i => i.Key));

  [Given("Bitbucket accepts a comment on pull request {int}")]
  public void GivenBitbucketAcceptsAComment(int id) =>
    _http.Expect(HttpMethod.Post, $"/rest/api/latest/projects/ACME/repos/thermostat/pull-requests/{id}/comments", HttpStatusCode.Created, "bitbucket/comment-created.json");

  [Given("Bitbucket refuses a comment on pull request {int} with 429 and then accepts it")]
  public void GivenBitbucketRefusesWith429ThenAccepts(int id)
  {
    var path = $"/rest/api/latest/projects/ACME/repos/thermostat/pull-requests/{id}/comments";
    _http.Expect(HttpMethod.Post, path, HttpStatusCode.TooManyRequests)
       .Expect(HttpMethod.Post, path, HttpStatusCode.Created, "bitbucket/comment-created.json");
  }

  [Given(@"^Bitbucket answers the diff of pull request (\d+) with its src:// and dst:// file names$")]
  public void GivenBitbucketAnswersTheDiff(int id) =>
    _http.Expect(HttpMethod.Get, $"/rest/api/latest/projects/ACME/repos/thermostat/pull-requests/{id}.diff", HttpStatusCode.OK, "bitbucket/pull-request-7.diff", "text/plain");

  [When("the factory reads the diff of pull request {int}")]
  public async Task WhenTheFactoryReadsTheDiff(int id) => _diff = await Bitbucket().GetPullRequestDiffAsync(Acme, id);

  [Then(@"^the diff names (\S+) with git's a/ and b/ prefixes$")]
  public void ThenTheDiffNamesTheFileWithGitPrefixes(string path) =>
    Assert.Equal([$"diff --git a/{path} b/{path}", $"--- a/{path}", $"+++ b/{path}"], _diff.Split('\n').Where(l => l.StartsWith("diff ", StringComparison.Ordinal) || l.StartsWith("--- ", StringComparison.Ordinal) || l.StartsWith("+++ ", StringComparison.Ordinal)));

  [Then("the lines of its hunk are as Bitbucket sent them")]
  public void ThenTheHunkIsUnchanged()
  {
    static string Hunk(string diff) => diff[diff.IndexOf("\n@@", StringComparison.Ordinal)..];
    Assert.Equal(Hunk(File.ReadAllText(RepositoryRoot.Combine("tests", "Factory.Tests", "Connectors", "Recorded", "bitbucket", "pull-request-7.diff"))), Hunk(_diff));
  }

  [Given("Bitbucket accepts a pull request")]
  public void GivenBitbucketAcceptsAPullRequest() =>
    _http.Expect(HttpMethod.Post, "/rest/api/latest/projects/ACME/repos/thermostat/pull-requests", HttpStatusCode.Created, "bitbucket/pull-request-created.json");

  [When("the factory comments {string} on line {int} of {word}")]
  public Task WhenTheFactoryComments(string text, int line, string path) => CommentAsync(text, new CommentAnchor(path, line));

  [When("the factory comments {string} on context line {int} of {word}")]
  public Task WhenTheFactoryCommentsOnAContextLine(string text, int line, string path) => CommentAsync(text, new CommentAnchor(path, line, CommentLineKind.Context));

  [When("the factory opens a pull request with a run report of {int} characters")]
  public async Task WhenTheFactoryOpensAPullRequest(int length) =>
    await Bitbucket().CreatePullRequestAsync(Acme, new NewPullRequest("ACME-101 night mode", new string('r', length), "factory/ACME-101-1", "main"));

  [Then("Bitbucket receives an anchor on {word} line {int} of the new file")]
  public void ThenBitbucketReceivesAnAnchor(string kind, int line)
  {
    using var body = JsonDocument.Parse(_http.Requests.Single().Body!);
    var anchor = body.RootElement.GetProperty("anchor");
    Assert.Equal((line, kind.ToUpperInvariant(), "TO"), (anchor.GetProperty("line").GetInt32(), anchor.GetProperty("lineType").GetString(), anchor.GetProperty("fileType").GetString()));
  }

  [Then("Bitbucket received the same comment twice and the factory got the posted comment")]
  public void ThenBitbucketReceivedTheCommentTwice()
  {
    Assert.Equal(2, _http.Requests.Count);
    Assert.Equal(_http.Requests[0].Body, _http.Requests[1].Body);
    Assert.True(_http.AllUsed);
    Assert.Equal(1L, _comment!.Id); // the id Bitbucket gave the recorded comment
  }

  [Then("Bitbucket receives a description of {int} characters that ends with a note that it was cut")]
  public void ThenBitbucketReceivesACutDescription(int length)
  {
    using var body = JsonDocument.Parse(_http.Requests.Single().Body!);
    var description = body.RootElement.GetProperty("description").GetString()!;
    Assert.Equal(length, description.Length);
    Assert.Contains($"cut to {length} characters", description);
  }

  private async Task CommentAsync(string text, CommentAnchor anchor) =>
    _comment = await Bitbucket().AddPullRequestCommentAsync(Acme, 7, text, anchor);

  /// <summary>The Bitbucket client as the orchestrator wires it: rate-limit retries (without waiting here), then the bearer token.</summary>
  private BitbucketClient Bitbucket()
  {
    var handler = new RateLimitRetryHandler((_, _) => Task.CompletedTask) { InnerHandler = new BearerTokenHandler(new StaticSecrets(RecordedHttp.Token), "bitbucket-token") { InnerHandler = _http } };
    var http = new HttpClient(handler) { BaseAddress = new Uri("https://bitbucket.example.test/") };
    return new BitbucketClient(http, new BitbucketOptions { BaseUrl = "https://bitbucket.example.test" }, _pusher, new StaticSecrets(RecordedHttp.Token));
  }

  [Then("the request carries the token in the Authorization header only")]
  public void ThenTheRequestCarriesTheTokenInTheHeaderOnly()
  {
    var request = _http.Requests.Single();
    Assert.Equal($"Bearer {RecordedHttp.Token}", request.Authorization);
    Assert.DoesNotContain(RecordedHttp.Token, request.PathAndQuery + request.Body);
  }

  [Given("a git remote holding the demo repository on main")]
  public async Task GivenAGitRemote()
  {
    _remote = Path.Combine(_temp.Path, "remote.git");
    var seed = Path.Combine(_temp.Path, "seed");
    Directory.CreateDirectory(seed);
    Git.CopyDemoRepo(seed);
    await Git.RunAsync(_temp.Path, "init", "--quiet", "--bare", _remote);
    await Git.RunAsync(seed, "init", "--quiet");
    await Git.RunAsync(seed, "add", "-A");
    await Git.RunAsync(seed, "-c", "user.name=seed", "-c", "user.email=seed@localhost", "commit", "--quiet", "-m", "demo repo");
    await Git.RunAsync(seed, "push", "--quiet", _remote, "HEAD:refs/heads/main");
  }

  [Given("the orchestrator pushed the {word} patch as {word}")]
  public Task GivenTheOrchestratorPushed(string ticket, string branch) =>
    _pusher.PushAsync(_remote, PushToken, branch, "main", null, FakeExecutor.LoadPatch(ticket)!, ticket, CancellationToken.None);

  [When("the orchestrator pushes the {word} patch as {word}")]
  public async Task WhenTheOrchestratorPushes(string ticket, string branch)
  {
    try
    {
      await _pusher.PushAsync(_remote, PushToken, branch, "main", null, FakeExecutor.LoadPatch(ticket)!, ticket, CancellationToken.None);
    }
    catch (InvalidOperationException e)
    {
      _error = e;
    }
  }

  [Then("the remote has {word} one commit ahead of main")]
  public async Task ThenTheRemoteHasTheBranch(string branch)
  {
    var (_, parent) = await Git.RunAsync(_remote, "rev-parse", $"refs/heads/{branch}~1");
    var (_, main) = await Git.RunAsync(_remote, "rev-parse", "refs/heads/main");
    Assert.Equal(main, parent);
  }

  [Then("the push is refused because the branch exists")]
  public void ThenThePushIsRefused() => Assert.EndsWith("already exists", _error?.Message);

  [Then("{word} still holds the {word} patch")]
  public async Task ThenTheBranchStillHolds(string branch, string ticket)
  {
    var (_, message) = await Git.RunAsync(_remote, "log", "-1", "--format=%s", $"refs/heads/{branch}");
    Assert.Equal(ticket, message.Trim());
  }

  [Given(@"^TeamCity build (\d+) published patch\.diff and reports/run-report\.json$")]
  public void GivenTeamCityPublished(long id) =>
    _http.Expect(HttpMethod.Get, $"/app/rest/builds/id:{id}/artifacts/children/", HttpStatusCode.OK, "teamcity/artifacts-root.json")
       .Expect(HttpMethod.Get, $"/app/rest/builds/id:{id}/artifacts/children/reports", HttpStatusCode.OK, "teamcity/artifacts-reports.json");

  [When("the factory lists the artifacts of build {long}")]
  public async Task WhenTheFactoryListsTheArtifacts(long id) =>
    _artifacts = await new TeamCityClient(_http.Client("https://teamcity.example.test/")).ListArtifactsAsync(id);

  [Then(@"^it gets (\S+) and (\S+)$")]
  public void ThenItGetsTheArtifacts(string a, string b) => Assert.Equal([a, b], _artifacts.Select(x => x.Path));

  [Given("the Jira base URL is configured as {word}")]
  public void GivenTheJiraBaseUrl(string url) => _jiraUrl = url;

  [When("the orchestrator wires the real connectors")]
  public void WhenTheOrchestratorWiresTheConnectors()
  {
    var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
    {
      ["Factory:Jira:BaseUrl"] = _jiraUrl,
      ["Factory:Bitbucket:BaseUrl"] = "https://bitbucket.example.test",
      ["Factory:TeamCity:BaseUrl"] = "https://teamcity.example.test",
    }).Build();
    var services = new ServiceCollection().AddSingleton<ISecretProvider>(new StaticSecrets("t"));
    _error = Record.Exception(() => services.AddFactoryConnectors(configuration));
  }

  [Then("it refuses to start with a message naming {word}")]
  public void ThenItRefusesToStart(string setting) => Assert.Contains(setting, Assert.IsType<InvalidOperationException>(_error).Message);

  public void Dispose() => _temp.Dispose();
}
