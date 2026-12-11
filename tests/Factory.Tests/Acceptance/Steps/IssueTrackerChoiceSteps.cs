using System.Net.Http.Json;
using Factory.Connectors.GitHub;
using Factory.Connectors.Jira;
using Factory.Core;
using Factory.Core.Audit;
using Factory.Core.Domain;
using Factory.Core.Ports;
using Factory.Core.Secrets;
using Factory.Persistence;
using Factory.Tests.Support;
using Factory.Web.Api;
using Factory.Web.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Reqnroll;

namespace Factory.Tests.Acceptance.Steps;

/// <summary>Step bindings of IssueTrackerChoice.feature (REQ-039). One instance per scenario.</summary>
[Binding]
public sealed class IssueTrackerChoiceSteps(DemoContext demo) : IDisposable
{
  private const string User = "demo.developer";

  private readonly Dictionary<string, string?> _settings = new()
  {
    ["Factory:Jira:BaseUrl"] = "https://jira.example.test",
    ["Factory:Bitbucket:BaseUrl"] = "https://bitbucket.example.test",
    ["Factory:TeamCity:BaseUrl"] = "https://teamcity.example.test",
  };

  private ServiceProvider? _services;
  private Refinement? _refinement;

  [Given(@"^the issue tracker is configured as GitHub for the repository ([\w.-]+)/([\w.-]+)$")]
  public void GivenGitHubIssues(string owner, string name)
  {
    _settings["Factory:IssueTracker"] = "GitHub";
    _settings["Factory:Repository:Owner"] = owner;
    _settings["Factory:Repository:Name"] = name;
  }

  [Given("the board name is {string}")]
  public void GivenTheBoardName(string name) => _settings["Factory:GitHub:IssueKeyPrefix"] = name;

  [Given("the GitHub token source is {string}")]
  public void GivenTheTokenSource(string source) => _settings["Factory:GitHub:TokenSource"] = source;

  [Given("no issue tracker is configured")]
  public void GivenNoIssueTracker() => _settings.Remove("Factory:IssueTracker");

  [When("the orchestrator wires the connectors for the configured issue tracker")]
  public void WhenTheOrchestratorWires()
  {
    var services = new ServiceCollection();
    services.AddSingleton<ISecretProvider>(new StaticSecrets("t"));
    services.AddSingleton(new SourceMirrorFolder("/data/mirror"));
    services.AddSingleton<ISourceMirror>(new DemoSourceMirror("/demo", "/data/mirror"));
    services.AddFactoryConnectors(new ConfigurationBuilder().AddInMemoryCollection(_settings).Build());
    _services = services.BuildServiceProvider();
  }

  [Then("the issue tracker port is the GitHub issues client")]
  public void ThenThePortIsGitHub()
  {
    Assert.IsType<GitHubIssueTracker>(_services!.GetRequiredService<IIssueTracker>());
    Assert.Null(_services!.GetService<JiraOptions>());
  }

  [Then("the issue tracker port is the Jira client")]
  public void ThenThePortIsJira() => Assert.IsType<JiraClient>(_services!.GetRequiredService<IIssueTracker>());

  [Then(@"^GitHub issue (\d+) is the ticket ([\w-]+)$")]
  public void ThenTheIssueIsTheTicket(int number, string key)
  {
    var project = _services!.GetRequiredService<IssueProject>();
    Assert.Equal(IssueTrackerSystem.GitHub, project.System);
    Assert.Equal(key, GitHubIssueKeys.Key(project.Key, number));
  }

  [Then("the GitHub token is asked from the GitHub CLI first")]
  public void ThenTheTokenComesFromGh() => Assert.IsType<GhCliSecretProvider>(_services!.GetRequiredService<ISecretProvider>());

  [Then("the GitHub token is read from the secret store only")]
  public void ThenTheTokenComesFromTheStore() => Assert.IsType<StaticSecrets>(_services!.GetRequiredService<ISecretProvider>());

  [Given("the demo factory takes its tickets from GitHub issues")]
  public void GivenTheDemoTakesGitHubIssues() => demo.App = new DemoApp { IssueTracker = "GitHub" };

  [Then(@"^the tickets (\w+)-(\d+) to \w+-(\d+) are synced from GitHub$")]
  public async Task ThenTheTicketsAreSynced(string prefix, int first, int last)
  {
    var keys = (await Service<TicketQueries>().ListAsync()).Select(t => t.Ticket.Key).ToList();
    Assert.Equal(Enumerable.Range(first, last - first + 1).Select(n => $"{prefix}-{n}"), keys.Order(Comparer<string>.Create((a, b) => Number(a).CompareTo(Number(b)))));
    var audit = await Service<IAuditLog>().ListAsync(50);
    Assert.Contains(audit, e => e.Action == TicketSync.AuditAction && e.Target == prefix && e.Details.EndsWith("synced from GitHub", StringComparison.Ordinal));
  }

  [Then("the health page names GitHub as the issue tracker")]
  public async Task ThenTheHealthPageNamesGitHub()
  {
    using var client = demo.RequireApp().CreateClient();
    var health = (await client.GetFromJsonAsync<HealthDto>("/api/health", WebApiSteps.Json))!;
    Assert.Equal("GitHub", health.IssueTracker);
    Assert.Contains("thermostat-<number>", health.Tickets);
  }

  [When(@"^I refine and approve the ticket ([\w-]+)$")]
  public async Task WhenIRefineAndApprove(string key)
  {
    var refinements = Service<RefinementService>();
    var refinement = await refinements.StartAsync(key, User);
    _refinement = await ApproveAsync(refinements, refinement);
  }

  [When("I refine and approve the new feature {string}")]
  public async Task WhenIRefineAndApproveTheNewFeature(string summary)
  {
    var refinements = Service<RefinementService>();
    var refinement = await refinements.StartNewFeatureAsync(summary, "Keep pipes from freezing.", User);
    _refinement = await ApproveAsync(refinements, refinement);
  }

  [When(@"^I start refining the ticket ([\w-]+)$")]
  public async Task WhenIStartRefining(string key) => _refinement = await Service<RefinementService>().StartAsync(key, User);

  [Then(@"^([\w-]+) has a sub-issue per sub-task and a comment with the spec in Markdown$")]
  public async Task ThenTheIssueHasSubIssuesAndTheComment(string key)
  {
    var issues = Service<IIssueTracker>();
    var subIssues = (await issues.ListIssuesAsync("thermostat")).Where(i => i.ParentKey == key).ToList();
    Assert.Equal(_refinement!.SubTasks.Count, subIssues.Count);
    Assert.Equal(subIssues.Select(i => i.Key).Order(), _refinement.SubTasks.Select(t => t.JiraKey!).Order());
    var comment = (await issues.GetIssueAsync(key))!.Comments[^1].Body;
    Assert.Contains("```gherkin", comment);
    Assert.DoesNotContain("{code}", comment);
  }

  [Then("the audit log names the writes issues.subtask and issues.comment")]
  public async Task ThenTheAuditLogNamesTheWrites()
  {
    var actions = (await Service<IAuditLog>().ListAsync(100)).Where(e => e.Actor == User).Select(e => e.Action).ToList();
    Assert.Equal(_refinement!.SubTasks.Count, actions.Count(a => a == "issues.subtask"));
    Assert.Single(actions, a => a == "issues.comment");
  }

  [Then(@"^the GitHub issue ([\w-]+) is created and synced as a ticket$")]
  public async Task ThenTheIssueIsCreated(string key)
  {
    Assert.Equal(key, _refinement!.TicketKey);
    var issue = (await Service<IIssueTracker>().GetIssueAsync(key))!;
    Assert.Equal(("Frost protection", "open", GitHubIssueTracker.DefaultType), (issue.Summary, issue.Status, issue.IssueType));
    Assert.Equal("Frost protection", (await Service<TicketQueries>().FindAsync(key))!.Summary);
    var audit = await Service<IAuditLog>().ListAsync(100);
    Assert.Contains(audit, e => e.Action == "issues.create" && e.Target == "thermostat");
  }

  [Then(@"^the plan of ([\w-]+) can be written$")]
  public async Task ThenThePlanCanBeWritten(string key)
  {
    var plan = await Service<PlanningService>().WriteAsync(key, User);
    Assert.Equal((key, PlanState.Drafted), (plan.TicketKey, plan.State));
  }

  [When(@"^the plan of ([\w-]+) is approved$")]
  public async Task WhenThePlanIsApproved(string key)
  {
    var plan = await Service<PlanningService>().WriteAsync(key, User);
    var start = await Service<PlanApprovalService>().ApproveAndStartAsync(plan.Id, User);
    Assert.True(start.Start.Accepted, string.Join("; ", start.Start.Problems));
  }

  [When("the night runner ticks")]
  public Task WhenTheNightRunnerTicks() => Service<NightRunner>().TickAsync();

  [Then(@"^the run of ([\w-]+) pushed a branch factory/([\w-]+)-<run> and commented on the GitHub issue$")]
  public async Task ThenTheRunPushedAndCommented(string key, string branchKey)
  {
    await using var db = await Service<IDbContextFactory<FactoryDbContext>>().CreateDbContextAsync();
    var run = await db.Runs.AsNoTracking().Include(r => r.Result).SingleAsync(r => r.TicketKey == key);
    Assert.Equal($"factory/{branchKey}-{run.Id}", run.Result?.Branch);
    var comment = (await Service<IIssueTracker>().GetIssueAsync(key))!.Comments[^1].Body;
    Assert.Contains($"factory/{branchKey}-{run.Id}", comment);
  }

  [Then(@"^the Jira issue ([A-Z]+-\d+) cannot be added as context because ""(.+)""$")]
  public async Task ThenJiraContextIsRefused(string key, string reason)
  {
    var error = await Assert.ThrowsAsync<RefinementRefusedException>(() => Service<RefinementService>().AddJiraContextAsync(_refinement!.Id, key, User));
    Assert.Contains(reason, error.Message);
  }

  [When("I name {string} in the chat")]
  public async Task WhenINameInTheChat(string text) =>
    _refinement = await Service<RefinementService>().AddMentionedContextAsync(_refinement!.Id, text, User);

  [Then(@"^the refinement's context is only the GitHub issue (\S+)$")]
  public void ThenTheContextIsOnlyTheGitHubIssue(string reference)
  {
    var item = Assert.Single(_refinement!.Context);
    Assert.Equal(ContextKind.GitHubIssue, item.Kind);
    Assert.Equal(reference, item.Reference);
  }

  [Then("naming only {string} in the chat is refused because {string}")]
  public async Task ThenNamingOnlyIsRefused(string text, string reason)
  {
    var error = await Assert.ThrowsAsync<RefinementRefusedException>(() => Service<RefinementService>().AddMentionedContextAsync(_refinement!.Id, text, User));
    Assert.Contains(reason, error.Message);
  }

  public void Dispose() => _services?.Dispose();

  private static async Task<Refinement> ApproveAsync(RefinementService refinements, Refinement refinement)
  {
    while (refinement.Step != RefinementStep.Done)
    {
      (refinement, var outcome) = await refinements.ReplyAsync(refinement.Id, refinement.Suggestion);
      Assert.True(outcome.Accepted, outcome.Problem);
    }

    return await refinements.ApproveAsync(refinement.Id, User);
  }

  private T Service<T>()
    where T : notnull => demo.RequireApp().Services.GetRequiredService<T>();

  private static int Number(string key) => int.Parse(key[(key.LastIndexOf('-') + 1)..], System.Globalization.CultureInfo.InvariantCulture);
}
