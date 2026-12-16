using System.Net;
using System.Text.Json;
using Factory.Connectors.TeamCity;
using Factory.Core.Ports;
using Factory.Tests.Support;

namespace Factory.Tests.Connectors;

/// <summary>REQ-015: one recorded-response test per TeamCity call (endpoints in docs/api-notes/teamcity.md).</summary>
public class TeamCityClientTests
{
  private readonly RecordedHttp _http = new();
  private readonly TeamCityClient _teamCity;

  public TeamCityClientTests()
  {
    _teamCity = new TeamCityClient(_http.Client("https://teamcity.example.test/"));
  }

  [Fact]
  public async Task TriggerBuildAsync_WhenCalled_ShouldQueueTheBuildTypeWithBranchAndProperties()
  {
    _http.Expect(HttpMethod.Post, "/app/rest/buildQueue", HttpStatusCode.OK, "teamcity/build-queued.json");

    var build = await _teamCity.TriggerBuildAsync("SoftwareFactory_AiRun", "factory/ACME-101-1", new Dictionary<string, string> { ["factory.bundleUrl"] = "https://factory.example.test/b/once" });

    Assert.Equal(
      """{"buildType":{"id":"SoftwareFactory_AiRun"},"branchName":"factory/ACME-101-1","properties":{"property":[{"name":"factory.bundleUrl","value":"https://factory.example.test/b/once"}]}}""",
      _http.Requests.Single().Body);
    Assert.Equal((4L, BuildState.Queued), (build.Id, build.State));
  }

  [Fact]
  public async Task GetBuildAsync_WhenFinished_ShouldMapStateAndStatus()
  {
    _http.Expect(HttpMethod.Get, "/app/rest/builds/id:6", HttpStatusCode.OK, "teamcity/build-finished.json");

    var build = await _teamCity.GetBuildAsync(6);

    Assert.Equal((BuildState.Finished, true, "Tests passed: 9"), (build!.State, build.Succeeded, build.StatusText));
  }

  [Fact]
  public async Task GetBuildAsync_WhenOnlyTheQueueKnowsTheBuild_ShouldAskTheQueue()
  {
    _http.Expect(HttpMethod.Get, "/app/rest/builds/id:4", HttpStatusCode.NotFound)
       .Expect(HttpMethod.Get, "/app/rest/buildQueue/id:4", HttpStatusCode.OK, "teamcity/build-queued-read.json");

    var build = await _teamCity.GetBuildAsync(4);

    Assert.Equal((BuildState.Queued, false), (build!.State, build.Succeeded));
  }

  [Fact]
  public async Task CancelBuildAsync_WhenTheBuildIsQueued_ShouldCancelItThroughTheQueueWithoutRequeueing()
  {
    _http.Expect(HttpMethod.Get, "/app/rest/builds/id:4", HttpStatusCode.OK, "teamcity/build-queued-read.json")
       .Expect(HttpMethod.Post, "/app/rest/buildQueue/id:4", HttpStatusCode.OK, "teamcity/build-queued-cancelled.json");

    await _teamCity.CancelBuildAsync(4, "run stopped");

    Assert.Equal("""{"comment":"run stopped","readdIntoQueue":false}""", _http.Requests[^1].Body);
  }

  [Fact]
  public async Task GetBuildAsync_WhenTheBuildIsQueued_ShouldReadItThroughBuilds()
  {
    // TeamCity 2026.2.3 answers builds/id:N for a queued build too; the queue is asked only on 404.
    _http.Expect(HttpMethod.Get, "/app/rest/builds/id:4", HttpStatusCode.OK, "teamcity/build-queued-read.json");

    var build = await _teamCity.GetBuildAsync(4);

    Assert.Equal((BuildState.Queued, 1), (build!.State, _http.Requests.Count));
  }

  [Fact]
  public async Task TriggerBuildAsync_WhenTheBuildConfigurationDoesNotExist_ShouldThrowKeyNotFound()
  {
    _http.Expect(HttpMethod.Post, "/app/rest/buildQueue", HttpStatusCode.NotFound);

    await Assert.ThrowsAsync<KeyNotFoundException>(() => _teamCity.TriggerBuildAsync("Missing", "main", new Dictionary<string, string>()));
  }

  [Fact]
  public async Task CancelBuildAsync_WhenTheBuildIsRunning_ShouldStopItThroughBuilds()
  {
    _http.Expect(HttpMethod.Get, "/app/rest/builds/id:6", HttpStatusCode.OK, "teamcity/build-running.json")
       .Expect(HttpMethod.Post, "/app/rest/builds/id:6", HttpStatusCode.OK, "teamcity/build-running.json");

    await _teamCity.CancelBuildAsync(6, "run stopped");

    Assert.Equal(2, _http.Requests.Count);
  }

  [Fact]
  public async Task CancelBuildAsync_WhenTheBuildIsFinished_ShouldSendNothing()
  {
    _http.Expect(HttpMethod.Get, "/app/rest/builds/id:6", HttpStatusCode.OK, "teamcity/build-finished.json");

    await _teamCity.CancelBuildAsync(6, "run stopped");

    Assert.Single(_http.Requests);
  }

  [Fact]
  public async Task GetBuildAsync_WhenNeitherKnowsTheBuild_ShouldReturnNull()
  {
    _http.Expect(HttpMethod.Get, "/app/rest/builds/id:9", HttpStatusCode.NotFound)
       .Expect(HttpMethod.Get, "/app/rest/buildQueue/id:9", HttpStatusCode.NotFound);

    Assert.Null(await _teamCity.GetBuildAsync(9));
  }

  [Fact]
  public async Task ListArtifactsAsync_WhenArtifactsHaveFolders_ShouldWalkThemAndListFilesByPath()
  {
    _http.Expect(HttpMethod.Get, "/app/rest/builds/id:6/artifacts/children/", HttpStatusCode.OK, "teamcity/artifacts-root.json")
       .Expect(HttpMethod.Get, "/app/rest/builds/id:6/artifacts/children/reports", HttpStatusCode.OK, "teamcity/artifacts-reports.json");

    var artifacts = await _teamCity.ListArtifactsAsync(6);

    // TeamCity 2026.2.3 sends no fullName: the path is the folder and the name.
    Assert.Equal([new BuildArtifact("patch.diff", 83), new BuildArtifact("reports/run-report.json", 64)], artifacts);
  }

  [Fact]
  public async Task DownloadArtifactAsync_WhenItExists_ShouldReturnTheContent()
  {
    _http.Expect(HttpMethod.Get, "/app/rest/builds/id:6/artifacts/content/reports/run-report.json", HttpStatusCode.OK, "teamcity/run-report.json");

    var bytes = await _teamCity.DownloadArtifactAsync(6, "reports/run-report.json");

    Assert.Equal("succeeded", JsonDocument.Parse(bytes).RootElement.GetProperty("status").GetString());
  }

  [Fact]
  public async Task DownloadArtifactAsync_WhenItIsLargerThanTheFactoryReads_ShouldRefuse()
  {
    // The build ran an agent and its code: it chooses how much it publishes.
    _http.ExpectBytes(HttpMethod.Get, "/app/rest/builds/id:6/artifacts/content/factory-out/trajectory.jsonl", HttpStatusCode.OK, new byte[BuildArtifact.MaxSize + 1], "text/plain");

    var error = await Assert.ThrowsAsync<ConnectorException>(() => _teamCity.DownloadArtifactAsync(6, "factory-out/trajectory.jsonl"));

    Assert.Contains("larger than the 32 MiB", error.Message);
  }

  [Fact]
  public async Task DownloadArtifactAsync_WhenItDoesNotExist_ShouldThrowKeyNotFound()
  {
    _http.Expect(HttpMethod.Get, "/app/rest/builds/id:6/artifacts/content/missing.txt", HttpStatusCode.NotFound, contentType: "application/xml");

    await Assert.ThrowsAsync<KeyNotFoundException>(() => _teamCity.DownloadArtifactAsync(6, "missing.txt"));
  }

  [Fact]
  public async Task AnyCall_WhenSent_ShouldCarryTheTokenAsBearerHeaderAndAskForJson()
  {
    _http.Expect(HttpMethod.Get, "/app/rest/builds/id:6", HttpStatusCode.OK, "teamcity/build-finished.json");

    await _teamCity.GetBuildAsync(6);

    Assert.Equal(($"Bearer {RecordedHttp.Token}", "application/json"), (_http.Requests.Single().Authorization, _http.Requests.Single().Accept));
  }

  [Fact]
  public async Task TriggerBuildAsync_WhenGivenAPassword_ShouldSendItAsAPasswordParameter()
  {
    _http.Expect(HttpMethod.Post, "/app/rest/buildQueue", HttpStatusCode.OK, "teamcity/build-queued.json");

    await _teamCity.TriggerBuildAsync("SoftwareFactory_AiRun", "main", new Dictionary<string, string>(), new Dictionary<string, string> { ["env.COPILOT_GITHUB_TOKEN"] = "t0k" });

    Assert.Equal(
      """{"buildType":{"id":"SoftwareFactory_AiRun"},"branchName":"main","properties":{"property":[{"name":"env.COPILOT_GITHUB_TOKEN","value":"t0k","type":{"rawValue":"password"}}]}}""",
      _http.Requests.Single().Body);
  }

  [Fact]
  public async Task CheckBuildTypeAsync_WhenTheBuildConfigurationExists_ShouldNameIt()
  {
    _http.Expect(HttpMethod.Get, "/app/rest/buildTypes/id:SoftwareFactory_AiRun?fields=id,name,paused", HttpStatusCode.OK, "teamcity/build-type.json");

    Assert.Equal("build configuration AI run (SoftwareFactory_AiRun) can be read", await _teamCity.CheckBuildTypeAsync("SoftwareFactory_AiRun"));
  }

  [Fact]
  public async Task CheckBuildTypeAsync_WhenTheBuildConfigurationIsPaused_ShouldSaySo()
  {
    _http.Expect(HttpMethod.Get, "/app/rest/buildTypes/id:SoftwareFactory_AiRun?fields=id,name,paused", HttpStatusCode.OK, "teamcity/build-type-paused.json");

    Assert.EndsWith("is paused", await _teamCity.CheckBuildTypeAsync("SoftwareFactory_AiRun"));
  }

  [Fact]
  public async Task CheckBuildTypeAsync_WhenTheBuildConfigurationDoesNotExist_ShouldSayWhich()
  {
    _http.Expect(HttpMethod.Get, "/app/rest/buildTypes/id:Missing?fields=id,name,paused", HttpStatusCode.NotFound);

    var error = await Assert.ThrowsAsync<KeyNotFoundException>(() => _teamCity.CheckBuildTypeAsync("Missing"));

    Assert.Equal("Build configuration Missing does not exist", error.Message);
  }
}
