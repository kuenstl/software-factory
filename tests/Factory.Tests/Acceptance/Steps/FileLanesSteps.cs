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

/// <summary>Step bindings of FileLanes.feature (REQ-bzw6). The night steps come from <see cref="DemoNightSteps"/>.</summary>
[Binding]
public sealed class FileLanesSteps(DemoContext demo)
{
  private IServiceProvider Services => demo.RequireApp().Services;

  [Given("the factory runs in demo mode where runs that share files wait")]
  public void GivenDemoModeWithFileLanes()
  {
    demo.Config = new FactoryConfigCopy();
    demo.Config.Replace("budgets.yaml", "waitForSharedFiles: false", "waitForSharedFiles: true");
    demo.App = new DemoApp { ConfigDirectory = demo.Config.Directory };
  }

  [Then(@"^the (ACME-\d+) run waits for the (ACME-\d+) run while it runs, because both plans change (\S+)$")]
  public async Task ThenItWaitsWhileItRuns(string waiting, string holder, string file)
  {
    var other = await RunAsync(holder);
    Assert.Equal($"Waits for run {other.Id} ({holder}) while it runs: both plans change {file}.", await WaitsAsync(waiting));
  }

  [Then(@"^the (ACME-\d+) run waits for the pull request of the (ACME-\d+) run, because both plans change (\S+)$")]
  public async Task ThenItWaitsForThePullRequest(string waiting, string holder, string file)
  {
    var other = await RunAsync(holder);
    Assert.Equal(
      $"Waits for run {other.Id} ({holder}) until its pull request #{other.Result!.PullRequestId} is merged or declined: both plans change {file}.",
      await WaitsAsync(waiting));
  }

  [Then(@"^the (ACME-\d+) (v\d+) run waits for the (ACME-\d+) run, planned before it, because both plans change (\S+)$")]
  public async Task ThenItWaitsBehindAnEarlierRun(string waiting, string version, string holder, string file)
  {
    var other = await RunAsync(holder);
    Assert.Equal($"Waits for run {other.Id} ({holder}), planned before it: both plans change {file}.", await WaitsAsync(waiting, version));
  }

  [Then(@"^GET /api/runs for the (ACME-\d+) run says why it waits$")]
  public async Task ThenTheApiSaysWhy(string key)
  {
    var run = await RunAsync(key);
    using var client = demo.RequireApp().CreateClient();
    var detail = await client.GetFromJsonAsync<RunDetailDto>($"/api/runs/{run.Id}", WebApiSteps.Json);
    Assert.Equal(await WaitsAsync(key), detail!.Waits);
  }

  [When(@"^the pull request of the (ACME-\d+) run is merged$")]
  public async Task WhenThePullRequestIsMerged(string key)
  {
    var run = await RunAsync(key);
    ((InMemoryBitbucket)Services.GetRequiredService<ISourceControl>()).SetState(run.Result!.PullRequestId!.Value, PullRequestState.Merged);
  }

  [Then(@"^the (ACME-\d+) run has ended$")]
  public async Task ThenTheRunHasEnded(string key) => await ThenTheVersionHasEnded(key, null);

  [Then(@"^the (ACME-\d+) (v\d+) run has ended$")]
  public async Task ThenTheVersionHasEnded(string key, string? version)
  {
    var run = await RunAsync(key, version);
    Assert.True(run.Status is not (RunStatus.Planned or RunStatus.Running), $"Run {run.Id} is {run.Status}: {Services.GetRequiredService<RunWaits>().Of(run.Id)}");
  }

  private async Task<string?> WaitsAsync(string key, string? version = null)
  {
    var run = await RunAsync(key, version);
    Assert.Equal(RunStatus.Planned, run.Status);
    return Services.GetRequiredService<RunWaits>().Of(run.Id);
  }

  private async Task<Run> RunAsync(string key, string? version = null)
  {
    await using var db = await Services.GetRequiredService<IDbContextFactory<FactoryDbContext>>().CreateDbContextAsync();
    var runs = await db.Runs.AsNoTracking().Include(r => r.Result).Where(r => r.TicketKey == key).OrderBy(r => r.Id).ToListAsync();
    return version is null ? runs[0] : runs.Single(r => r.PromptVersion == version);
  }
}
