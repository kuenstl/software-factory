using Factory.Core.Bundles;
using Factory.Core.Evidence;
using Factory.Web.Hosting;

namespace Factory.Tests.Web;

/// <summary>REQ-h8t7: the stores remove the files of one run and of no other.</summary>
public sealed class RunDataRetentionTests : IDisposable
{
  private readonly string _root = Path.Combine(Path.GetTempPath(), "factory-retention-" + Guid.NewGuid().ToString("N"));

  public void Dispose()
  {
    if (Directory.Exists(_root))
    {
      Directory.Delete(_root, recursive: true);
    }
  }

  private string File(string name, string text = "12345")
  {
    var path = Path.Combine(_root, name);
    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
    System.IO.File.WriteAllText(path, text);
    return path;
  }

  [Fact]
  public void BundleStoreRemove_WhenTheRunHasCriticRoundsAndAReplay_ShouldRemoveThemAndLeaveOtherRuns()
  {
    string[] own = ["run-7/manifest.json", "run-7.zip", "run-7.zip.sha256", "run-7-critic-1/manifest.json", "run-7-critic-1.zip", "run-7-critic-1.zip.sha256", "replays/run-7/manifest.json"];
    string[] others = ["run-70/manifest.json", "run-70.zip", "run-70.zip.sha256", "run-71-critic-1.zip", "replays/run-70/manifest.json"];
    foreach (var name in own.Concat(others))
    {
      File(name);
    }

    var bytes = new BundleStore(_root).Remove(7);

    Assert.Equal(own.Length * 5, bytes);
    Assert.All(own, name => Assert.False(System.IO.File.Exists(Path.Combine(_root, name)), name));
    Assert.All(others, name => Assert.True(System.IO.File.Exists(Path.Combine(_root, name)), name));
    Assert.False(Directory.Exists(Path.Combine(_root, "run-7")));
  }

  [Fact]
  public void Remove_WhenTheRunHasNoFiles_ShouldRemoveNothing()
  {
    Assert.Equal(0, new BundleStore(Path.Combine(_root, "none")).Remove(7));
    Assert.Equal(0, new TrajectoryStore(Path.Combine(_root, "none")).Remove(7));
    Assert.Equal(0, new EvidenceStore(Path.Combine(_root, "none")).Remove(7));
    Directory.CreateDirectory(_root);
    Assert.Equal(0, new BundleStore(_root).Remove(7));
  }

  [Fact]
  public void TrajectoryStoreRemove_WhenTheRunHasATrajectory_ShouldRemoveOnlyIt()
  {
    File("run-7.jsonl");
    var other = File("run-70.jsonl");

    Assert.Equal(5, new TrajectoryStore(_root).Remove(7));

    Assert.Equal([other], Directory.GetFiles(_root));
  }

  [Fact]
  public void EvidenceStoreRemove_WhenFilesWereSetAside_ShouldRemoveThemToo()
  {
    File("run-7-evidence.zip");
    File("run-7-evidence.zip.sha256");
    File("run-7-evidence.zip.unrecorded-20261216T000000000Z");
    var other = File("run-70-evidence.zip");

    Assert.Equal(15, new EvidenceStore(_root).Remove(7));

    Assert.Equal([other], Directory.GetFiles(_root));
  }
}
