using Factory.Core.Ports;

namespace Factory.Tests.Connectors.Contracts;

/// <summary>
/// REQ-015: what every <see cref="IBuildServer"/> must do. Implementations
/// under test know the build configuration <see cref="BuildType"/>.
/// </summary>
public abstract class BuildServerContract
{
  protected abstract IBuildServer CreateBuildServer();

  protected abstract string BuildType { get; }

  [Fact]
  public async Task TriggerBuildAsync_WhenBuildTypeExists_ShouldQueueABuildThatCanBeRead()
  {
    var server = CreateBuildServer();

    var build = await server.TriggerBuildAsync(BuildType, "factory/ACME-101-1", new Dictionary<string, string>());

    var read = await server.GetBuildAsync(build.Id);
    Assert.Equal((BuildType, "factory/ACME-101-1", BuildState.Queued), (read!.BuildTypeId, read.Branch, read.State));
  }

  [Fact]
  public async Task TriggerBuildAsync_WhenBuildTypeIsUnknown_ShouldThrowKeyNotFound()
  {
    await Assert.ThrowsAsync<KeyNotFoundException>(() => CreateBuildServer().TriggerBuildAsync("Nope", "main", new Dictionary<string, string>()));
  }

  [Fact]
  public async Task GetBuildAsync_WhenBuildDoesNotExist_ShouldReturnNull()
  {
    Assert.Null(await CreateBuildServer().GetBuildAsync(987_654));
  }

  [Fact]
  public async Task ListArtifactsAsync_WhenBuildDoesNotExist_ShouldThrowKeyNotFound()
  {
    await Assert.ThrowsAsync<KeyNotFoundException>(() => CreateBuildServer().ListArtifactsAsync(987_654));
  }

  [Fact]
  public async Task DownloadArtifactAsync_WhenArtifactDoesNotExist_ShouldThrowKeyNotFound()
  {
    var server = CreateBuildServer();
    var build = await server.TriggerBuildAsync(BuildType, "main", new Dictionary<string, string>());

    await Assert.ThrowsAsync<KeyNotFoundException>(() => server.DownloadArtifactAsync(build.Id, "missing.txt"));
  }
}
