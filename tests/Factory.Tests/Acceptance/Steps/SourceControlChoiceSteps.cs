using System.Net;
using System.Text;
using System.Text.Json;
using Factory.Connectors.Bitbucket;
using Factory.Connectors.Git;
using Factory.Connectors.GitHub;
using Factory.Core.Ports;
using Factory.Core.Secrets;
using Factory.Tests.Support;
using Factory.Web.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Reqnroll;

namespace Factory.Tests.Acceptance.Steps;

/// <summary>Step bindings of SourceControlChoice.feature (REQ-031). One instance per scenario.</summary>
[Binding]
public sealed class SourceControlChoiceSteps : IDisposable
{
  private readonly Dictionary<string, string?> _settings = new()
  {
    ["Factory:BitbucketProjectKey"] = "acme",
    ["Factory:Jira:BaseUrl"] = "https://jira.example.test",
    ["Factory:Bitbucket:BaseUrl"] = "https://bitbucket.example.test",
    ["Factory:TeamCity:BaseUrl"] = "https://teamcity.example.test",
  };

  private readonly RecordedHttp _http = new();
  private ServiceProvider? _services;
  private string _header = "";
  private string _token = "";

  [Given("the source control system is configured as GitHub")]
  public void GivenGitHubIsConfigured() => _settings["Factory:SourceControl"] = "GitHub";

  [Given("no source control system is configured")]
  public void GivenNoSystemIsConfigured() => _settings.Remove("Factory:SourceControl");

  [When("the orchestrator wires the connectors for the configured system")]
  public void WhenTheOrchestratorWires()
  {
    var services = new ServiceCollection();
    services.AddSingleton<ISecretProvider>(new StaticSecrets("t"));
    services.AddSingleton(new SourceMirrorFolder("/data/mirror"));
    services.AddSingleton<ISourceMirror>(new DemoSourceMirror("/demo", "/data/mirror"));
    services.AddFactoryConnectors(new ConfigurationBuilder().AddInMemoryCollection(_settings).Build());
    _services = services.BuildServiceProvider();
  }

  [Then("the source control port is the GitHub client")]
  public void ThenThePortIsGitHub() => Assert.IsType<GitHubClient>(_services!.GetRequiredService<ISourceControl>());

  [Then("the source control port is the Bitbucket client")]
  public void ThenThePortIsBitbucket() => Assert.IsType<BitbucketClient>(_services!.GetRequiredService<ISourceControl>());

  [Then("the source mirror clones {word}")]
  public void ThenTheMirrorClones(string url)
  {
    Assert.IsType<GitSourceMirror>(_services!.GetRequiredService<ISourceMirror>());
    Assert.Equal(url, _services!.GetRequiredService<GitHubClient>().CloneUrl(new RepositoryRef("acme", "thermostat")));
  }

  [Given("GitHub has pull request {int} with head commit {word}")]
  public void GivenGitHubHasAPullRequest(int id, string commit)
  {
    Assert.Contains(commit, File.ReadAllText(RepositoryRoot.Combine("tests", "Factory.Tests", "Connectors", "Recorded", "github", "pull-request-7.json")));
    _http.Expect(HttpMethod.Get, $"/repos/acme/thermostat/pulls/{id}", HttpStatusCode.OK, "github/pull-request-7.json")
       .Expect(HttpMethod.Post, $"/repos/acme/thermostat/pulls/{id}/comments", HttpStatusCode.Created, "github/review-comment-created.json");
  }

  [When("the factory comments {string} on GitHub on line {int} of {word}")]
  public async Task WhenTheFactoryCommentsOnGitHub(string text, int line, string path)
  {
    var github = new GitHubClient(_http.Client("https://api.github.com/"), new GitHubOptions(), new RecordingPusher(), new StaticSecrets(RecordedHttp.Token));
    await github.AddPullRequestCommentAsync(new RepositoryRef("acme", "thermostat"), 7, text, new CommentAnchor(path, line));
  }

  [Then("GitHub receives a review comment on the right side of line {int} at commit {word}")]
  public void ThenGitHubReceivesAReviewComment(int line, string commit)
  {
    using var body = JsonDocument.Parse(_http.Requests[^1].Body!);
    var root = body.RootElement;
    Assert.Equal((line, "RIGHT", commit), (root.GetProperty("line").GetInt32(), root.GetProperty("side").GetString(), root.GetProperty("commit_id").GetString()));
  }

  [When("git authorises a push with the token {word}")]
  public void WhenGitAuthorises(string token)
  {
    _token = token;
    _header = new GitHubOptions().GitAuthorization(token);
  }

  [Then("the header is Basic auth for x-access-token with that token")]
  public void ThenTheHeaderIsBasicAuth() =>
    Assert.Equal("x-access-token:" + _token, Encoding.UTF8.GetString(Convert.FromBase64String(_header["Basic ".Length..])));

  public void Dispose() => _services?.Dispose();
}
