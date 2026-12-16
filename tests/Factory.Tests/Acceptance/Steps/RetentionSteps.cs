using System.Net;
using System.Net.Http.Json;
using Factory.Core.Audit;
using Factory.Core.Bundles;
using Factory.Core.Domain;
using Factory.Core.Evidence;
using Factory.Persistence;
using Factory.Tests.Support;
using Factory.Web.Api;
using Factory.Web.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Reqnroll;

namespace Factory.Tests.Acceptance.Steps;

/// <summary>Step bindings of Retention.feature (REQ-h8t7). The night comes from <see cref="DemoNightSteps"/>.</summary>
[Binding]
public sealed class RetentionSteps(DemoContext demo)
{
  private string? _sha256;

  private IServiceProvider Services => demo.RequireApp().Services;

  [Given(@"^the factory runs in demo mode keeping run files for (\d+) days$")]
  public void GivenDemoModeKeepingRunFiles(int days) =>
    demo.App = new DemoApp { Settings = { ["Factory:Retention:Days"] = days.ToString(System.Globalization.CultureInfo.InvariantCulture) } };

  [When(@"^(\d+) days pass$")]
  public void WhenDaysPass(int days) => demo.RequireApp().Time.Advance(TimeSpan.FromDays(days));

  [When("the factory removes the files of old runs")]
  public async Task WhenTheFactoryRemovesTheFilesOfOldRuns()
  {
    _sha256 = (await RunAsync()).EvidenceSha256;
    await Services.GetRequiredService<RunDataRetention>().SweepAsync();
  }

  [Then("the run's context bundle, trajectory and evidence bundle are gone")]
  public async Task ThenTheFilesAreGone()
  {
    var run = await RunAsync();
    var bundles = Services.GetRequiredService<BundleStore>();
    Assert.Empty(Directory.EnumerateFileSystemEntries(bundles.Root, $"run-{run.Id}*"));
    Assert.Empty(Directory.EnumerateFiles(Services.GetRequiredService<TrajectoryStore>().Root, $"run-{run.Id}.*"));
    Assert.Empty(Directory.EnumerateFiles(Services.GetRequiredService<EvidenceStore>().Root, $"run-{run.Id}-*"));
    Assert.NotNull(run.DataRemovedAt);
  }

  [Then("the run page still shows the run's summary and patch")]
  public async Task ThenTheRunPageStillShowsTheRun()
  {
    var detail = await DetailAsync();
    Assert.True(detail.Ended);
    Assert.NotEmpty(detail.Summary);
    Assert.StartsWith("diff --git", detail.Patch);
    Assert.Empty(detail.Trajectory);
  }

  [Then("the run page shows the evidence as removed, with the SHA-256 it had")]
  public async Task ThenTheRunPageShowsTheEvidenceAsRemoved()
  {
    var evidence = (await DetailAsync()).Evidence!;
    Assert.NotNull(_sha256);
    Assert.Equal(("Removed", _sha256, demo.RequireApp().Time.GetUtcNow()), (evidence.State, evidence.Sha256, evidence.RemovedAt));
  }

  [Then("downloading the run's evidence bundle is not found")]
  public async Task ThenDownloadingIsNotFound()
  {
    using var client = demo.RequireApp().CreateClient();
    var id = (await RunAsync()).Id;
    using var download = await client.GetAsync($"/api/runs/{id}/evidence");
    using var check = await client.GetAsync($"/api/runs/{id}/evidence/check");
    Assert.Equal((HttpStatusCode.NotFound, HttpStatusCode.NotFound), (download.StatusCode, check.StatusCode));
  }

  [Then("the audit log records {string} for the run with the SHA-256 it had")]
  public async Task ThenTheAuditLogRecordsTheRemoval(string action)
  {
    var id = (await RunAsync()).Id;
    var entry = Assert.Single(await Services.GetRequiredService<IAuditLog>().ListAsync(200), e => e.Action == action && e.Target == $"run {id}");
    Assert.Equal(RunDataRetention.Actor, entry.Actor);
    Assert.Contains(_sha256!, entry.Details, StringComparison.Ordinal);
  }

  private async Task<Run> RunAsync()
  {
    await using var db = await Services.GetRequiredService<IDbContextFactory<FactoryDbContext>>().CreateDbContextAsync();
    return await db.Runs.AsNoTracking().OrderBy(r => r.Id).FirstAsync();
  }

  private async Task<RunDetailDto> DetailAsync()
  {
    using var client = demo.RequireApp().CreateClient();
    return (await client.GetFromJsonAsync<RunDetailDto>($"/api/runs/{(await RunAsync()).Id}", WebApiSteps.Json))!;
  }
}
