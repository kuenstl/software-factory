using System.IO.Compression;
using System.Net;
using Factory.Connectors.Fakes;
using Factory.Core.Audit;
using Factory.Core.Execution;
using Factory.Core.Outbound;
using Factory.Core.Ports;
using Factory.Executors.BuildAgent;
using Factory.Web.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Reqnroll;

namespace Factory.Tests.Acceptance.Steps;

/// <summary>Step bindings of BuildAgentExecutor.feature (REQ-014 AC2).</summary>
[Binding]
public sealed class BuildAgentExecutorSteps(DemoContext demo)
{
  private BundleLink? _link;
  private HttpResponseMessage? _response;

  private IServiceProvider Services => demo.RequireApp().Services;

  private InMemoryTeamCity TeamCity => (InMemoryTeamCity)Services.GetRequiredService<IBuildServer>();

  [Then(@"^TeamCity queued (\w+) with a bundle link and the run id$")]
  public async Task ThenTeamCityQueued(string buildType)
  {
    var build = (await TeamCity.GetBuildAsync(1_001))!;
    Assert.Equal(buildType, build.BuildTypeId);
    var parameters = TeamCity.ParametersOf(build.Id);
    Assert.Matches("^http://localhost:5114/factory/bundles/[A-Za-z0-9_-]{43}$", parameters[BuildAgentExecutor.BundleUrlParameter]);
    Assert.Equal("1", parameters[BuildAgentExecutor.RunIdParameter]);
  }

  [Then("the Copilot token was its only password parameter")]
  public void ThenTheTokenWasTheOnlyPassword()
  {
    Assert.Equal([BuildAgentExecutor.TokenParameter], TeamCity.PasswordNamesOf(1_001));
    Assert.DoesNotContain(TeamCity.ParametersOf(1_001).Values, v => v.Contains(DemoSecretProvider.StandInCopilotToken));
  }

  [Then("the audit log records the TeamCity build by {string}")]
  public async Task ThenTheAuditLogRecordsTheBuild(string actor) =>
    Assert.Contains(await Services.GetRequiredService<IAuditLog>().ListAsync(200), e => e.Action == OutboundWriter.BuildTrigger && e.Actor == actor);

  [Then("no bundle link is left open")]
  public void ThenNoLinkIsOpen() => Assert.Equal(0, Services.GetRequiredService<BundleLinks>().Open);

  [Given(@"^a bundle link for run (\d+)$")]
  public void GivenABundleLink(int runId)
  {
    using var zip = new MemoryStream();
    using (var archive = new ZipArchive(zip, ZipArchiveMode.Create, leaveOpen: true))
    {
      using var writer = new StreamWriter(archive.CreateEntry("bundle/run.json").Open());
      writer.Write($"{{\"runId\":{runId}}}");
    }

    _link = Services.GetRequiredService<BundleLinks>().Issue(runId, zip.ToArray(), TimeSpan.FromMinutes(15));
  }

  [Given(@"^(\d+) minutes pass$")]
  public void GivenMinutesPass(int minutes) => demo.RequireApp().Time.Advance(TimeSpan.FromMinutes(minutes));

  [When("a build agent downloads it")]
  [When("a build agent downloads it again")]
  public async Task WhenAnAgentDownloads()
  {
    using var client = demo.RequireApp().CreateClient();
    _response = await client.GetAsync($"/factory/bundles/{_link!.Token}");
  }

  [Then(@"^it gets the bundle zip of run (\d+)$")]
  public async Task ThenItGetsTheZip(int runId)
  {
    Assert.Equal(HttpStatusCode.OK, _response!.StatusCode);
    Assert.Equal("application/zip", _response.Content.Headers.ContentType?.MediaType);
    Assert.Equal("no-store", _response.Headers.CacheControl?.ToString());
    using var archive = new ZipArchive(await _response.Content.ReadAsStreamAsync());
    using var reader = new StreamReader(archive.GetEntry("bundle/run.json")!.Open());
    Assert.Contains($"\"runId\":{runId}", await reader.ReadToEndAsync());
  }

  [Then("the download is refused")]
  public void ThenTheDownloadIsRefused() => Assert.Equal(HttpStatusCode.NotFound, _response!.StatusCode);

  [Then("the audit log records the download and the refusal")]
  public async Task ThenTheAuditLogRecordsBoth()
  {
    var entries = await Services.GetRequiredService<IAuditLog>().ListAsync(200);
    Assert.Contains(entries, e => e.Action == "bundle.download" && e.Actor == BundleEndpoint.Actor && e.Target == "run 7");
    Assert.Contains(entries, e => e.Action == "bundle.refused");
  }
}
