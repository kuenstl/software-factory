using System.Text;
using Factory.Connectors.Fakes;
using Factory.Core.Ports;

namespace Factory.Tests.Connectors;

public class InMemoryTeamCityTests
{
  private readonly InMemoryTeamCity _teamCity = DemoData.CreateTeamCity();

  [Fact]
  public async Task TriggerBuildAsync_WhenBuildTypeExists_ShouldQueueTheBuild()
  {
    var build = await _teamCity.TriggerBuildAsync(DemoData.AiBuildType, "main", new Dictionary<string, string>());

    Assert.Equal(BuildState.Queued, build.State);
  }

  [Fact]
  public async Task TriggerBuildAsync_WhenBuildTypeIsUnknown_ShouldThrow()
  {
    await Assert.ThrowsAsync<KeyNotFoundException>(() => _teamCity.TriggerBuildAsync("Nope", "main", new Dictionary<string, string>()));
  }

  [Fact]
  public async Task Finish_WhenBuildRan_ShouldPublishTheArtifacts()
  {
    var build = await _teamCity.TriggerBuildAsync(DemoData.AiBuildType, "main", new Dictionary<string, string>());
    _teamCity.Start(build.Id);

    _teamCity.Finish(build.Id, succeeded: true, new Dictionary<string, byte[]> { ["patch.diff"] = Encoding.UTF8.GetBytes("diff") });

    Assert.Equal("diff", Encoding.UTF8.GetString(await _teamCity.DownloadArtifactAsync(build.Id, "patch.diff")));
  }

  [Fact]
  public async Task GetBuildAsync_WhenBuildFinished_ShouldReportTheOutcome()
  {
    var build = await _teamCity.TriggerBuildAsync(DemoData.AiBuildType, "main", new Dictionary<string, string>());
    _teamCity.Start(build.Id);
    _teamCity.Finish(build.Id, succeeded: false, new Dictionary<string, byte[]>());

    var finished = await _teamCity.GetBuildAsync(build.Id);

    Assert.Equal((BuildState.Finished, false), (finished!.State, finished.Succeeded));
  }

  [Fact]
  public async Task Start_WhenBuildAlreadyFinished_ShouldThrow()
  {
    var build = await _teamCity.TriggerBuildAsync(DemoData.AiBuildType, "main", new Dictionary<string, string>());
    _teamCity.Finish(build.Id, succeeded: true, new Dictionary<string, byte[]>());

    Assert.Throws<InvalidOperationException>(() => _teamCity.Start(build.Id));
  }
}
