using System.Globalization;
using System.Net.Http.Json;
using Factory.Connectors.Fakes;
using Factory.Core.Domain;
using Factory.Core.Ports;
using Factory.Persistence;
using Factory.Tests.Support;
using Factory.Web.Api;
using Factory.Web.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Reqnroll;

namespace Factory.Tests.Acceptance.Steps;

/// <summary>Step bindings of RealMode.feature (REQ-031, ADR-0033).</summary>
[Binding]
public sealed class RealModeSteps : IDisposable
{
  private readonly RealModeApp _app = new();
  private Exception? _start;

  /// <summary>The app of the scenario, for the steps of other real-mode features (REQ-008).</summary>
  internal RealModeApp App => _app;

  [Given("the factory starts in real mode as a desktop backend")]
  public void GivenRealMode() => _ = _app.Services;

  [Given("real mode is configured with {word} set to {string}")]
  public void GivenASetting(string setting, string value) => _app.Settings[setting] = value;

  [When("the factory starts")]
  public void WhenTheFactoryStarts() => _start = Record.Exception(() => _app.Services);

  [Given("real mode waits at most {double} seconds for the ticket sync at start")]
  public void GivenAStartupSyncTimeout(double seconds) =>
    _app.Settings["Factory:StartupSyncTimeout"] = TimeSpan.FromSeconds(seconds).ToString("c", CultureInfo.InvariantCulture);

  [Given("Jira does not answer")]
  public void GivenJiraDoesNotAnswer() => _app.ExtraServices = s => s.AddSingleton<IIssueTracker, SilentJira>();

  [Given("the factory runs in real mode against a tracker that answers")]
  public void GivenATrackerThatAnswers()
  {
    _app.ExtraServices = s => s.AddSingleton<IIssueTracker>(_ => DemoData.CreateJira(TimeProvider.System));
    _ = _app.Services;
  }

  [When("the issue {string} is created in the tracker")]
  public Task WhenAnIssueIsCreated(string summary) =>
    _app.Services.GetRequiredService<IIssueTracker>().CreateIssueAsync("ACME", new NewIssue(summary, "Created while the factory runs."));

  [When("the ticket sync comes round")]
  public Task WhenTheTicketSyncComesRound() => _app.Services.GetRequiredService<TicketSyncLoop>().TickAsync();

  [Then("{string} is a ticket")]
  public async Task ThenItIsATicket(string summary)
  {
    await using var db = await _app.Services.GetRequiredService<IDbContextFactory<FactoryDbContext>>().CreateDbContextAsync();
    Assert.True(await db.Tickets.AnyAsync(t => t.Summary == summary), $"no ticket \"{summary}\"");
  }

  [Then("the audit log has {int} ticket sync")]
  public async Task ThenTheAuditLogHasTicketSyncs(int count)
  {
    await using var db = await _app.Services.GetRequiredService<IDbContextFactory<FactoryDbContext>>().CreateDbContextAsync();
    Assert.Equal(count, await db.AuditEntries.CountAsync(e => e.Action == TicketSync.AuditAction));
  }

  [Then("the factory is running")]
  public void ThenTheFactoryIsRunning() => Assert.Null(_start);

  [Then("the health page says the tickets could not be synced because {string}")]
  public async Task ThenTheSyncFailedBecause(string error) => Assert.Equal(error, (await HealthAsync()).TicketSync?.Error);

  [Then("the start stops naming {string}")]
  public void ThenTheStartStopsNaming(string named) =>
    Assert.Contains(named, Assert.IsType<InvalidOperationException>(_start).Message);

  [Then("the health page names the real Jira, Bitbucket and TeamCity clients")]
  public async Task ThenTheHealthPageNamesTheRealClients()
  {
    var health = await HealthAsync();
    Assert.Equal(("Production", "JiraClient", "BitbucketClient", "TeamCityClient"),
      (health.Mode, health.Jira.Split(' ')[0], health.SourceControl.Split(' ')[0], health.BuildServer));
  }

  [Then("the only executor is {string}")]
  public async Task ThenTheOnlyExecutorIs(string name) => Assert.Equal([name], (await HealthAsync()).Executors);

  [Then("the health page says the tickets could not be synced because {string} is not configured")]
  public async Task ThenTheSyncFailedForTheSecret(string secret)
  {
    var sync = (await HealthAsync()).TicketSync;
    Assert.NotNull(sync);
    Assert.Null(sync.Tickets);
    Assert.Equal($"Secret '{secret}' is not configured", sync.Error);
  }

  private async Task<HealthDto> HealthAsync() =>
    (await _app.CreateSignedInClient().GetFromJsonAsync<HealthDto>("/api/health", WebApiSteps.Json))!;

  public void Dispose() => _app.Dispose();

  /// <summary>A Jira behind a VPN that is not up yet: every call waits until it is cancelled.</summary>
  private sealed class SilentJira : IIssueTracker
  {
    public async Task<IReadOnlyList<Issue>> ListIssuesAsync(string projectKey, CancellationToken ct = default)
    {
      await Task.Delay(Timeout.Infinite, ct);
      return [];
    }

    public Task<Issue?> GetIssueAsync(string key, CancellationToken ct = default) => throw new NotSupportedException();

    public Task<IssueComment> AddCommentAsync(string issueKey, string body, CancellationToken ct = default) => throw new NotSupportedException();

    public Task<Issue> CreateSubTaskAsync(string parentKey, string summary, string description, CancellationToken ct = default) => throw new NotSupportedException();

    public Task<Issue> CreateIssueAsync(string projectKey, NewIssue issue, CancellationToken ct = default) => throw new NotSupportedException();

    public IReadOnlyList<string> FeatureIssueTypes => ["Story"];

    public string? StatusFor(WorkflowStep step) => null;

    public Task TransitionAsync(string issueKey, string status, CancellationToken ct = default) => throw new NotSupportedException();
  }
}
