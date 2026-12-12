using System.Net;
using Factory.Connectors.GitHub;
using Factory.Connectors.Jira;
using Factory.Core;
using Factory.Core.Domain;
using Factory.Core.Ports;
using Factory.Core.Secrets;
using Factory.Persistence;
using Factory.Tests.Support;
using Factory.Web.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Reqnroll;

namespace Factory.Tests.Acceptance.Steps;

/// <summary>Step bindings of IssueTrackerChoice.feature (REQ-039). One instance per scenario.</summary>
[Binding]
public sealed class IssueTrackerChoiceSteps : IDisposable
{
  private readonly Dictionary<string, string?> _settings = new()
  {
    ["Factory:Repository:Owner"] = "acme",
    ["Factory:Jira:BaseUrl"] = "https://jira.example.test",
    ["Factory:Bitbucket:BaseUrl"] = "https://bitbucket.example.test",
    ["Factory:TeamCity:BaseUrl"] = "https://teamcity.example.test",
  };

  private readonly RecordedHttp _http = new();
  private ServiceProvider? _services;
  private DemoApp? _app;
  private SetupReport? _report;

  [Given("the issue tracker is configured as GitHub Issues of {word}")]
  public void GivenGitHubIssuesIsConfigured(string repository)
  {
    var (owner, name) = Split(repository);
    _settings["Factory:IssueTracker"] = "GitHubIssues";
    _settings["Factory:IssueRepository:Owner"] = owner;
    _settings["Factory:IssueRepository:Name"] = name;
  }

  [Given("no issue tracker is configured")]
  public void GivenNoTrackerIsConfigured() => _settings.Remove("Factory:IssueTracker");

  [When("the orchestrator wires the connectors for the configured tracker")]
  public void WhenTheOrchestratorWires()
  {
    var services = new ServiceCollection();
    services.AddSingleton<ISecretProvider>(new StaticSecrets("t"));
    services.AddSingleton(new SourceMirrorFolder("/data/mirror"));
    services.AddSingleton<ISourceMirror>(new DemoSourceMirror("/demo", "/data/mirror"));
    services.AddFactoryConnectors(new ConfigurationBuilder().AddInMemoryCollection(_settings).Build());
    _services = services.BuildServiceProvider();
  }

  [Then("the page of issue {word} is {word}")]
  public void ThenThePageOfTheIssueIs(string key, string url) =>
    Assert.Equal(url, _services!.GetRequiredService<IssueLinks>().For(key)?.AbsoluteUri);

  [Then("the issue tracker port is the GitHub Issues client for {word}")]
  public void ThenThePortIsGitHubIssues(string repository) =>
    Assert.Equal(repository, Assert.IsType<GitHubIssueTracker>(_services!.GetRequiredService<IIssueTracker>()).Project);

  [Then("the issue tracker port is the Jira client")]
  public void ThenThePortIsJira() => Assert.IsType<JiraClient>(_services!.GetRequiredService<IIssueTracker>());

  [Given("GitHub has issues 1 and 2, pull request 3 and issue 4 as a sub-issue of issue 1 in {word}")]
  public void GivenGitHubHasIssues(string repository)
  {
    for (var sync = 0; sync < 2; sync++)
    {
      _http.Expect(HttpMethod.Get, $"/repos/{repository}/issues?state=all&sort=created&direction=asc&per_page=3&page=1", HttpStatusCode.OK, "github/tracker-issues-page1.json")
       .Expect(HttpMethod.Get, $"/repos/{repository}/issues?state=all&sort=created&direction=asc&per_page=3&page=2", HttpStatusCode.OK, "github/tracker-issues-page2.json");
    }
  }

  private string? _staleTicket;

  [Given("the factory database still holds the demo ticket {word}")]
  public void GivenTheDatabaseHoldsAStaleTicket(string key) => _staleTicket = key;

  [When("the factory syncs the tickets from GitHub Issues")]
  public async Task WhenTheFactorySyncs()
  {
    var tracker = new GitHubIssueTracker(_http.Client("https://api.github.com/"), new GitHubOptions { PageSize = 3 }, new RepositoryRef("acme", "webshop"));
    _app = new DemoApp
    {
      ExtraServices = s =>
      {
        s.AddSingleton<IIssueTracker>(tracker);
        s.PostConfigure<FactoryOptions>(o =>
        {
          o.IssueTracker = IssueTrackerSystem.GitHubIssues;
          o.IssueRepository = new RepositoryOptions { Owner = "acme", Name = "webshop" };
        });
      },
    };

    // Starting the app syncs once (FactoryStartup); the step syncs again, as the night run does.
    if (_staleTicket is not null)
    {
      // As a data folder that ran the demo before ADR-0064 holds it.
      await using var db = await _app.Services.GetRequiredService<IDbContextFactory<FactoryDbContext>>().CreateDbContextAsync();
      db.Tickets.Add(new Ticket { Key = _staleTicket, Summary = "Show the target temperature", Status = "To Do" });
      await db.SaveChangesAsync();
    }

    await _app.Services.GetRequiredService<TicketSync>().SyncAsync("test");
    Assert.True(_http.AllUsed);
  }

  [Then("the tickets are {word} and {word}")]
  public async Task ThenTheTicketsAre(string first, string second)
  {
    await using var db = await _app!.Services.GetRequiredService<IDbContextFactory<FactoryDbContext>>().CreateDbContextAsync();
    Assert.Equal([first, second], await db.Tickets.OrderBy(t => t.Key).Select(t => t.Key).ToListAsync());
  }

  [Then("the audit log says {string}")]
  public async Task ThenTheAuditLogSays(string text)
  {
    await using var db = await _app!.Services.GetRequiredService<IDbContextFactory<FactoryDbContext>>().CreateDbContextAsync();
    Assert.Contains(await db.AuditEntries.Where(e => e.Action == TicketSync.AuditAction).Select(e => e.Details).ToListAsync(), d => d == text);
  }

  [Given("this machine's settings choose GitHub Issues, GitHub and GitHub Actions for {word}")]
  public void GivenTheSettingsChooseGitHub(string repository)
  {
    var (owner, name) = Split(repository);
    _settings.Clear();
    _settings["Factory:Hosting"] = "Desktop";
    _settings["Factory:Secrets"] = "Protected";
    _settings["Factory:IssueTracker"] = "GitHubIssues";
    _settings["Factory:SourceControl"] = "GitHub";
    _settings["Factory:BuildServer"] = "GitHubActions";
    _settings["Factory:Repository:Owner"] = owner;
    _settings["Factory:Repository:Name"] = name;
    _settings["Factory:Executors:CopilotSdk:Enabled"] = "true";
  }

  [When("the first-run check runs")]
  public void WhenTheCheckRuns() =>
    _report = RealModeReadiness.Check(new ConfigurationBuilder().AddInMemoryCollection(_settings).Build(), FactoryMode.Demo, "/data", "/data/settings.json", []);

  [Then("the tokens it asks for are {word} and {word}")]
  public void ThenTheTokensAre(string first, string second)
  {
    Assert.Equal([first, second], _report!.Secrets.Select(s => s.Name));
    Assert.Equal(["token " + first], _report.Items.Single(i => i.Key == "tokens").Missing);
    Assert.True(_report.Items.Where(i => i.Key != "tokens").All(i => i.Done));
  }

  [Given("the GitHub token source is {string}")]
  public void GivenTheTokenSource(string source) => _settings["Factory:GitHub:TokenSource"] = source;

  [Then("the GitHub token is optional and no token is missing")]
  public void ThenTheGitHubTokenIsOptional()
  {
    Assert.False(_report!.Secrets.Single(s => s.Name == "github-token").Required);
    Assert.Empty(_report.Items.Single(i => i.Key == "tokens").Missing);
  }

  [Then("the GitHub token is asked from the GitHub CLI first")]
  public void ThenTheTokenComesFromGh() => Assert.IsType<GhCliSecretProvider>(_services!.GetRequiredService<ISecretProvider>());

  [Then("the GitHub token is read from the secret store only")]
  public void ThenTheTokenComesFromTheStore() => Assert.IsType<StaticSecrets>(_services!.GetRequiredService<ISecretProvider>());

  private Issue? _issue;

  [Given("GitHub issue {int} of {word} lists three items under {string}")]
  public void GivenAnIssueWithCriteria(int number, string repository, string heading)
  {
    Assert.Equal("## Acceptance criteria", heading);
    _http.Expect(HttpMethod.Get, $"/repos/{repository}/issues/{number}", HttpStatusCode.OK, "github/tracker-issue-5-criteria.json")
       .Expect(HttpMethod.Get, $"/repos/{repository}/issues/{number}/comments?per_page=3&page=1", HttpStatusCode.OK, "github/issue-comments-page1.json");
  }

  [When("the factory reads the ticket {word}")]
  public async Task WhenTheFactoryReads(string key) =>
    _issue = await new GitHubIssueTracker(_http.Client("https://api.github.com/"), new GitHubOptions { PageSize = 3 }, new RepositoryRef("acme", "webshop")).GetIssueAsync(key);

  [Then("its acceptance criteria are those three items")]
  public void ThenTheCriteriaAreTheItems() =>
    Assert.Equal(["A long press locks the buttons", "Unlocking needs another long press", "The display shows a lock"], _issue!.AcceptanceCriteria);

  private static (string Owner, string Name) Split(string repository) =>
    repository.Split('/') is [var owner, var name] ? (owner, name) : throw new ArgumentException(repository);

  public void Dispose()
  {
    _services?.Dispose();
    _app?.Dispose();
  }
}
