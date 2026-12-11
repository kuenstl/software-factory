using Factory.Connectors.Bitbucket;
using Factory.Connectors.Git;
using Factory.Core.Ports;
using Factory.Tests.Support;
using Reqnroll;

namespace Factory.Tests.Acceptance.Steps;

/// <summary>Step bindings of SourceMirror.feature (REQ-021). A local bare repository stands in for Bitbucket.</summary>
[Binding]
public sealed class SourceMirrorSteps : IDisposable
{
  private readonly TempDirectory _temp = new();
  private DemoRemote _remote = null!;
  private GitSourceMirror _mirror = null!;
  private string _folder = "";
  private SourceSnapshot? _snapshot;
  private Exception? _error;
  private IAsyncDisposable? _hold;
  private Task<SourceSnapshot>? _pending;

  [Given("Bitbucket holds the demo repository on main")]
  public async Task GivenBitbucketHoldsTheDemoRepository()
  {
    _remote = await DemoRemote.CreateAsync(_temp.Path);
    _folder = Path.Combine(_temp.Path, "mirror");
    _mirror = new GitSourceMirror(_remote.Path, _folder, new StaticSecrets("t"), new BitbucketOptions(), "Bitbucket");
  }

  [Given("the source mirror was refreshed")]
  [When("the source mirror is refreshed")]
  public async Task WhenTheSourceMirrorIsRefreshed() => _snapshot = await _mirror.RefreshAsync("main");

  [When("the source mirror is refreshed for branch {word}")]
  public async Task WhenTheSourceMirrorIsRefreshedFor(string branch) =>
    _error = await Record.ExceptionAsync(() => _mirror.RefreshAsync(branch));

  [When("a teammate pushes {word} to main")]
  public Task WhenATeammatePushes(string file) => _remote.CommitFileAsync(file, "pushed by a teammate");

  [Given("someone left {word} in the mirror")]
  public Task GivenSomeoneLeft(string file) => File.WriteAllTextAsync(Path.Combine(_folder, file), "left behind");

  [Given("the mirror is held")]
  public async Task GivenTheMirrorIsHeld() => _hold = await _mirror.HoldAsync();

  [When("a refresh of the source mirror starts")]
  public void WhenARefreshStarts() => _pending = _mirror.RefreshAsync("main");

  [When("the hold ends")]
  public async Task WhenTheHoldEnds()
  {
    Assert.False(_pending!.IsCompleted);
    await _hold!.DisposeAsync();
  }

  [Then("the refresh finishes at the remote's head of main")]
  public async Task ThenTheRefreshFinishes()
  {
    _snapshot = await _pending!;
    Assert.Equal(await _remote.HeadAsync(), _snapshot.Commit);
  }

  [Then("the mirror is at the remote's head of main")]
  public async Task ThenTheMirrorIsAtTheHead() => Assert.Equal(await _remote.HeadAsync(), _snapshot!.Commit);

  [Then("the mirror's working tree has {word}")]
  public void ThenTheWorkingTreeHas(string file) => Assert.True(File.Exists(Path.Combine(_folder, file)));

  [Then("the mirror's working tree has no {word}")]
  public void ThenTheWorkingTreeHasNo(string file) => Assert.False(File.Exists(Path.Combine(_folder, file)));

  [Then("the refresh is refused before git runs")]
  public void ThenTheRefreshIsRefused()
  {
    Assert.IsType<ArgumentException>(_error);
    Assert.False(Directory.Exists(_folder));
  }

  public void Dispose() => _temp.Dispose();
}
