using System.Globalization;
using System.Net.Http.Json;
using Factory.Core.Domain;
using Factory.Core.Health;
using Factory.Tests.Support;
using Factory.Web.Api;
using Factory.Web.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Reqnroll;

namespace Factory.Tests.Acceptance.Steps;

/// <summary>
/// Step bindings of HealthAndSettings.feature (REQ-008): in demo mode through <see cref="DemoContext"/>,
/// in real mode through the app of <see cref="RealModeSteps"/>.
/// </summary>
[Binding]
public sealed class HealthSteps(DemoContext demo, RealModeSteps real)
{
  /// <summary>Stands in for a token; the health page must never show it.</summary>
  private const string StoredValue = "stored-token-value-never-shown";

  /// <summary>Stands in for a replaced token; neither the page nor the audit log may show it.</summary>
  private const string NewValue = "replaced-token-value-never-shown";

  private ConnectionsDto? _connections;
  private HealthDto? _health;
  private HttpResponseMessage? _replaced;

  [Given(@"^today is (\d{4}-\d{2}-\d{2})$")]
  public void GivenToday(string date)
  {
    var day = DateOnly.ParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture);
    // Noon UTC: the same day in every time zone the tests run in.
    var clock = new FixedTimeProvider(new DateTimeOffset(day.ToDateTime(new TimeOnly(12, 0)), TimeSpan.Zero));
    var before = real.App.ExtraServices;
    real.App.ExtraServices = services =>
    {
      before?.Invoke(services);
      services.AddSingleton<TimeProvider>(clock);
    };
  }

  [Given(@"^real mode has ""([\w-]+)"" stored, expiring on (\d{4}-\d{2}-\d{2})$")]
  public async Task GivenAStoredToken(string secret, string date) =>
    await ProtectedSecretStore.Open(real.App.DataDirectory)
      .SetSecretAsync(secret, StoredValue, DateOnly.ParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture));

  [When("the connectivity checks run")]
  public async Task WhenTheChecksRun() => _connections = await GetAsync<ConnectionsDto>("/api/health/connections");

  [When("I open the health page")]
  public async Task WhenIOpenTheHealthPage() => _health = await GetAsync<HealthDto>("/api/health");

  [Then(@"^every check reaches its system: (.+)$")]
  public void ThenEveryCheckReaches(string systems)
  {
    Assert.Equal(systems.Split(", "), _connections!.Checks.Select(c => c.System));
    Assert.All(_connections.Checks, c => Assert.True(c.Reachable, $"{c.System}: {c.Detail}"));
  }

  [Then("the {string} check fails because {string}")]
  public void ThenTheCheckFails(string system, string because)
  {
    var check = _connections!.Checks.Single(c => c.System == system);
    Assert.Equal((false, because), (check.Reachable, check.Detail));
  }

  [Then("there is a {string} check")]
  public void ThenThereIsACheck(string system) => Assert.Contains(_connections!.Checks, c => c.System == system);

  [Then("there is no {string} check")]
  public void ThenThereIsNoCheck(string system) => Assert.DoesNotContain(_connections!.Checks, c => c.System == system);

  [Then(@"^the health page shows ""([\w-]+)"" as (\w+) with (\d+) days left$")]
  public async Task ThenTheTokenIs(string secret, TokenState state, int days)
  {
    var token = (await HealthAsync()).Tokens!.Single(t => t.Secret == secret);
    Assert.Equal((state, (int?)days), (token.State, token.DaysLeft));
  }

  [Then(@"^the health page shows ""([\w-]+)"" as (\w+)$")]
  public async Task ThenTheTokenIs(string secret, TokenState state)
  {
    var token = (await HealthAsync()).Tokens!.Single(t => t.Secret == secret);
    Assert.Equal((state, false, (DateOnly?)null), (token.State, token.Stored, token.ExpiresOn));
  }

  [Then("the health page shows no token value")]
  public async Task ThenNoTokenValue()
  {
    await ProtectedSecretStore.Open(real.App.DataDirectory).SetSecretAsync("bitbucket-token", StoredValue);
    var body = await (await Client().GetAsync("/api/health")).Content.ReadAsStringAsync();
    Assert.Contains("bitbucket-token", body);
    Assert.DoesNotContain(StoredValue, body);
  }

  [Then(@"^Needs you lists ""Renew token"" for ""([\w-]+)"" before every stage$")]
  public async Task ThenNeedsYouListsRenewal(string secret)
  {
    var items = (await GetAsync<OverviewDto>("/api/overview")).Items;
    var renew = items.Single(i => i.Kind == AttentionKind.RenewToken);
    Assert.Equal((secret, "Renew token", "health", (int?)null), (renew.Subject, renew.Action, renew.Page, renew.Stage));
    Assert.All(items.TakeWhile(i => i.Kind != AttentionKind.RenewToken), i => Assert.Null(i.Stage));
  }

  [Then(@"^Needs you lists no ""Renew token""$")]
  public async Task ThenNeedsYouListsNoRenewal() =>
    Assert.DoesNotContain((await GetAsync<OverviewDto>("/api/overview")).Items, i => i.Kind == AttentionKind.RenewToken);

  [When(@"^I replace ""([\w-]+)"" on the health page, valid until (\d{4}-\d{2}-\d{2})$")]
  public async Task WhenIReplaceAToken(string secret, string date)
  {
    var client = Client();
    client.DefaultRequestHeaders.Add(FactoryApi.RequestHeader, "1");
    _replaced = await client.PutAsJsonAsync($"/api/health/tokens/{secret}", new TokenRequest(NewValue, Day(date)));
  }

  [Then(@"^the health page does not list ""([\w-]+)""$")]
  public async Task ThenTheTokenIsNotListed(string secret) => Assert.DoesNotContain((await HealthAsync()).Tokens!, t => t.Secret == secret);

  [Then(@"^the protected store holds the new ""([\w-]+)""$")]
  public async Task ThenTheStoreHoldsTheNewToken(string secret) =>
    Assert.Equal(NewValue, await ProtectedSecretStore.Open(real.App.DataDirectory).GetSecretAsync(secret));

  [Then(@"^the audit log records ""([\w.]+)"" of ""([\w-]+)"" until (\d{4}-\d{2}-\d{2}), without the value$")]
  public async Task ThenTheAuditLogRecordsTheReplacement(string action, string secret, string date)
  {
    Assert.Equal(System.Net.HttpStatusCode.NoContent, _replaced!.StatusCode);
    var log = await GetAsync<AuditLogDto>("/api/audit");
    var entry = Assert.Single(log.Entries, e => e.Action == action);
    Assert.Equal((secret, $"valid until {date}"), (entry.Target, entry.Details));
    Assert.DoesNotContain(log.Entries, e => e.Details.Contains(NewValue, StringComparison.Ordinal));
  }

  [Then("the token is refused with status {int}")]
  public void ThenTheTokenIsRefused(int status) => Assert.Equal(status, (int)_replaced!.StatusCode);

  [Then(@"^it names the commit of factory/$")]
  public void ThenItNamesTheCommit() => Assert.False(string.IsNullOrWhiteSpace(_health!.ConfigCommit));

  [Then(@"^the ""(\w+)"" run budget is (\d+) AI credits, (\d+) tokens and (\d+) minutes$")]
  public void ThenTheRunBudgetIs(string runType, decimal credits, int tokens, int minutes) =>
    Assert.Equal(new RunBudgetDto(runType, credits, tokens, minutes), _health!.Budgets!.Single(b => b.RunType == runType));

  [Then("every run type has a run budget")]
  public void ThenEveryRunTypeHasABudget() =>
    Assert.Equal(_health!.RunTypes.Prepend("default"), _health.Budgets!.Select(b => b.RunType));

  private static DateOnly Day(string date) => DateOnly.ParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture);

  private async Task<HealthDto> HealthAsync() => await GetAsync<HealthDto>("/api/health");

  private async Task<T> GetAsync<T>(string path) => (await Client().GetFromJsonAsync<T>(path, WebApiSteps.Json))!;

  // A scenario runs either the demo app or the real-mode app.
  private HttpClient Client() => demo.App is { } app ? app.CreateClient() : real.App.CreateSignedInClient();
}
