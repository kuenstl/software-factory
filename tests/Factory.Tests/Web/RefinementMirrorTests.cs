using Factory.Core;
using Factory.Core.Ports;
using Factory.Tests.Support;
using Factory.Web.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Factory.Tests.Web;

/// <summary>REQ-002 AC24: the mirror the refinement agent reads is refreshed when due, survives a failed refresh, and is held during the turn.</summary>
public sealed class RefinementMirrorTests : IDisposable
{
  private readonly TempDirectory _temp = new();
  private readonly FixedTimeProvider _time = new();
  private readonly RecordingMirror _mirror = new();

  public void Dispose() => _temp.Dispose();

  private string Folder => Path.Combine(_temp.Path, "mirror");

  private RefinementMirror Create() => new(
    _mirror, new SourceMirrorFolder(Folder), Options.Create(new FactoryOptions { BaseBranch = "main" }), _time, NullLogger<RefinementMirror>.Instance);

  [Fact]
  public async Task ReadAsync_WhenRefreshedWithinFreshFor_ShouldNotRefreshAgain()
  {
    var reads = Create();
    await (await reads.ReadAsync()).DisposeAsync();
    _time.Advance(RefinementMirror.FreshFor - TimeSpan.FromSeconds(1));

    await (await reads.ReadAsync()).DisposeAsync();

    Assert.Equal(["refresh main", "hold", "release", "hold", "release"], _mirror.Log);
  }

  [Fact]
  public async Task ReadAsync_WhenFreshForHasPassed_ShouldRefreshAgain()
  {
    var reads = Create();
    await (await reads.ReadAsync()).DisposeAsync();
    _time.Advance(RefinementMirror.FreshFor);

    await (await reads.ReadAsync()).DisposeAsync();

    Assert.Equal(2, _mirror.Log.Count(e => e == "refresh main"));
  }

  [Fact]
  public async Task ReadAsync_WhenTheRefreshFailsAndAMirrorExists_ShouldHoldTheExistingMirror()
  {
    Directory.CreateDirectory(Path.Combine(Folder, ".git"));
    _mirror.Failure = new InvalidOperationException("The source mirror cannot fetch main from Bitbucket");

    await (await Create().ReadAsync()).DisposeAsync();

    Assert.Equal(["refresh main", "hold", "release"], _mirror.Log);
  }

  [Fact]
  public async Task ReadAsync_WhenTheRefreshFailsAndNoMirrorExists_ShouldFailAndRetryOnTheNextTurn()
  {
    _mirror.Failure = new InvalidOperationException("The source mirror cannot fetch main from Bitbucket");
    var reads = Create();

    await Assert.ThrowsAsync<InvalidOperationException>(() => reads.ReadAsync());
    _mirror.Failure = null;
    await (await reads.ReadAsync()).DisposeAsync();

    Assert.Equal(["refresh main", "refresh main", "hold", "release"], _mirror.Log);
  }

  [Fact]
  public async Task ReadAsync_WhenCancelled_ShouldNotTreatItAsAFailedRefresh()
  {
    Directory.CreateDirectory(Path.Combine(Folder, ".git"));
    _mirror.Failure = new OperationCanceledException();

    await Assert.ThrowsAsync<OperationCanceledException>(() => Create().ReadAsync());
  }

  private sealed class RecordingMirror : ISourceMirror
  {
    public List<string> Log { get; } = [];

    public Exception? Failure { get; set; }

    public Task<SourceSnapshot> RefreshAsync(string branch, CancellationToken ct = default)
    {
      Log.Add($"refresh {branch}");
      return Failure is null ? Task.FromResult(new SourceSnapshot("/mirror", "abc")) : Task.FromException<SourceSnapshot>(Failure);
    }

    public Task<IAsyncDisposable> HoldAsync(CancellationToken ct = default)
    {
      Log.Add("hold");
      return Task.FromResult<IAsyncDisposable>(new Release(Log));
    }

    private sealed class Release(List<string> log) : IAsyncDisposable
    {
      public ValueTask DisposeAsync()
      {
        log.Add("release");
        return ValueTask.CompletedTask;
      }
    }
  }
}
