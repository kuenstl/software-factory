using Factory.Web.Hosting;

namespace Factory.Tests.Web;

/// <summary>REQ-006 AC9, QUAL-010: a run's trajectory, stored for its page and readable by the factory's account only.</summary>
public sealed class TrajectoryStoreTests : IDisposable
{
  private readonly string _root = Path.Combine(Path.GetTempPath(), "trajectories-" + Guid.NewGuid().ToString("N"));

  public void Dispose()
  {
    if (Directory.Exists(_root))
    {
      Directory.Delete(_root, recursive: true);
    }
  }

  [Fact]
  public void Write_WhenThereAreLines_ShouldStoreThemForReading()
  {
    var store = new TrajectoryStore(_root);

    var path = store.Write(7, ["{\"kind\":\"tool-start\"}", "{\"kind\":\"error\",\"text\":\"two\nlines\"}"]);

    var (lines, total) = store.ReadTail(path);
    Assert.Equal(2, total);
    Assert.Equal(["{\"kind\":\"tool-start\"}", "{\"kind\":\"error\",\"text\":\"two lines\"}"], lines);
  }

  [Fact]
  public void Write_WhenTheTrajectoryIsEmpty_ShouldStoreNothing()
  {
    Assert.Null(new TrajectoryStore(_root).Write(7, []));
  }

  [Fact]
  public void Write_WhenTheRunHasATrajectoryAlready_ShouldReplaceIt()
  {
    var store = new TrajectoryStore(_root);
    store.Write(7, ["old", "older"]);

    var path = store.Write(7, ["new"]);

    Assert.Equal(["new"], store.ReadTail(path).Lines);
  }

  [Fact]
  public void Write_OnUnix_ShouldLetOnlyTheFactorysAccountReadIt()
  {
    if (OperatingSystem.IsWindows())
    {
      return;
    }

    var path = new TrajectoryStore(_root).Write(7, ["line"])!;

    Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(path));
  }

  [Fact]
  public void ReadTail_WhenTheTrajectoryIsLong_ShouldKeepTheLastLinesEachCut()
  {
    var store = new TrajectoryStore(_root);
    var path = store.Write(7, [.. Enumerable.Range(1, 5).Select(i => $"line {i}"), new string('x', TrajectoryStore.MaxLineLength + 10)]);

    var (lines, total) = store.ReadTail(path, max: 2);

    Assert.Equal(6, total);
    Assert.Equal(["line 5", new string('x', TrajectoryStore.MaxLineLength) + "…"], lines);
  }

  [Fact]
  public void ReadTail_WhenThePathIsOutsideTheStoreOrMissing_ShouldReadNothing()
  {
    var store = new TrajectoryStore(_root);
    var outside = Path.Combine(Path.GetTempPath(), $"outside-{Guid.NewGuid():N}.jsonl");
    File.WriteAllText(outside, "secret\n");
    try
    {
      Assert.Equal(0, store.ReadTail(outside).Total);
      Assert.Equal(0, store.ReadTail(Path.Combine(_root, "run-9.jsonl")).Total);
      Assert.Equal(0, store.ReadTail(null).Total);
    }
    finally
    {
      File.Delete(outside);
    }
  }
}
