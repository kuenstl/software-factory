using Factory.Tests.Support;
using Factory.Web.Hosting;

namespace Factory.Tests.Web;

/// <summary>REQ-021 AC7: demo mode's mirror is built beside its folder and moved into place when complete.</summary>
public sealed class DemoSourceMirrorTests : IDisposable
{
  private readonly TempDirectory _temp = new();

  public void Dispose() => _temp.Dispose();

  [Fact]
  public async Task RefreshAsync_WhenAnEarlierBuildWasLeftHalfMade_ShouldBuildTheMirror()
  {
    var source = Path.Combine(_temp.Path, "source");
    Git.CopyDemoRepo(source);
    var folder = Path.Combine(_temp.Path, "mirror");
    Directory.CreateDirectory(folder);
    await File.WriteAllTextAsync(Path.Combine(folder, "half-copied.txt"), "left by a cancelled build");
    Directory.CreateDirectory(folder + ".building");
    await File.WriteAllTextAsync(Path.Combine(folder + ".building", "stray.txt"), "left by a cancelled build");

    var snapshot = await new DemoSourceMirror(source, folder).RefreshAsync("main");

    Assert.Equal(40, snapshot.Commit.Length);
    Assert.True(File.Exists(Path.Combine(folder, "src", "Acme.Thermostat", "Thermostat.cs")));
    Assert.False(File.Exists(Path.Combine(folder, "half-copied.txt")));
    Assert.False(Directory.Exists(folder + ".building"));
  }
}
