using System.Net.Http.Json;
using Factory.Tests.Support;
using Factory.Web.Api;
using Reqnroll;

namespace Factory.Tests.Acceptance.Steps;

/// <summary>Step bindings of RealMode.feature (REQ-031, ADR-0033).</summary>
[Binding]
public sealed class RealModeSteps : IDisposable
{
  private readonly RealModeApp _app = new();
  private Exception? _start;

  [Given("the factory starts in real mode as a desktop backend")]
  public void GivenRealMode() => _ = _app.Services;

  [Given("real mode is configured with {word} set to {string}")]
  public void GivenASetting(string setting, string value) => _app.Settings[setting] = value;

  [When("the factory starts")]
  public void WhenTheFactoryStarts() => _start = Record.Exception(() => _app.Services);

  [Then("the start stops naming {string}")]
  public void ThenTheStartStopsNaming(string named) =>
    Assert.Contains(named, Assert.IsType<InvalidOperationException>(_start).Message);

  [Then("the health page names the real Jira, Bitbucket and TeamCity clients")]
  public async Task ThenTheHealthPageNamesTheRealClients()
  {
    var health = await HealthAsync();
    Assert.Equal(("Production", "JiraClient", "BitbucketClient", "TeamCityClient"),
      (health.Mode, health.Jira.Split(' ')[0], health.Bitbucket.Split(' ')[0], health.TeamCity));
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
}
