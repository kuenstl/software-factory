using System.Net;
using System.Text.Json;
using Factory.Core.Domain;
using Factory.Web.Api;
using Reqnroll;

namespace Factory.Tests.Acceptance.Steps;

/// <summary>
/// Step bindings of GettingStarted.feature (REQ-035): the API gives the getting-started page its setup checks
/// and its first ticket. The page itself is tested with Vitest (<c>ui/src/lib/onboarding.test.ts</c>) and
/// Playwright (<c>ui/e2e/getting-started.spec.ts</c>).
/// </summary>
[Binding]
public sealed class GettingStartedSteps(DemoContext demo)
{
  [Then("the response names the mode {string}")]
  public async Task ThenTheResponseNamesTheMode(string mode) =>
    Assert.Equal(mode, (await ReadAsync<HealthDto>()).Mode);

  [Then("the response names how many tickets were synced from Jira, without an error")]
  public async Task ThenTheResponseNamesTheTicketSync()
  {
    var sync = (await ReadAsync<HealthDto>()).TicketSync;
    Assert.NotNull(sync);
    Assert.Null(sync.Error);
    Assert.True(sync.Tickets > 0, $"{sync.Tickets} tickets synced");
  }

  [Then("the response names a valid factory configuration with its commit")]
  public async Task ThenTheResponseNamesAValidConfiguration()
  {
    var health = await ReadAsync<HealthDto>();
    Assert.True(health.ConfigValid, string.Join("; ", health.ConfigProblems));
    Assert.False(string.IsNullOrEmpty(health.ConfigCommit));
  }

  [Then("the response names at least one executor and the night window")]
  public async Task ThenTheResponseNamesExecutorsAndTheNight()
  {
    var health = await ReadAsync<HealthDto>();
    Assert.NotEmpty(health.Executors);
    Assert.NotNull(health.Night);
  }

  [Then("the response names the factory configuration as not valid, with its problems")]
  public async Task ThenTheResponseNamesAnInvalidConfiguration()
  {
    var health = await ReadAsync<HealthDto>();
    Assert.False(health.ConfigValid);
    Assert.NotEmpty(health.ConfigProblems);
  }

  [Then("the response names the four stages I to IV in workflow order")]
  public async Task ThenTheResponseNamesTheFourStages()
  {
    var stages = (await ReadAsync<OverviewDto>()).Stages;
    Assert.Equal(["I", "II", "III", "IV"], stages.Select(s => s.Numeral));
    Assert.Equal([1, 2, 3, 4], stages.Select(s => s.Stage));
  }

  [Then(@"^the first ticket to refine in the response is (ACME-\d+) with the page (\S+)$")]
  public async Task ThenTheFirstTicketToRefineIs(string key, string page)
  {
    var first = (await ReadAsync<OverviewDto>()).Items.First(i => i.Kind == AttentionKind.Refine);
    Assert.Equal(key, first.TicketKey);
    Assert.Equal(page, first.Page);
  }

  // The body is buffered, so several Then steps can read one response.
  private async Task<T> ReadAsync<T>()
  {
    Assert.Equal(HttpStatusCode.OK, demo.Response!.StatusCode);
    await demo.Response.Content.LoadIntoBufferAsync();
    return JsonSerializer.Deserialize<T>(await demo.Response.Content.ReadAsStringAsync(), WebApiSteps.Json)!;
  }
}
