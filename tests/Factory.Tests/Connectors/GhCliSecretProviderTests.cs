using Factory.Connectors.GitHub;
using Factory.Core.Secrets;
using Factory.Tests.Support;

namespace Factory.Tests.Connectors;

/// <summary>
/// REQ-039 AC8, ADR-0056: the GitHub token from the GitHub CLI's sign-in, else the stored one. The fake <c>gh</c>
/// is a POSIX shell script, so these tests check nothing on Windows; the wiring tests cover the rest there.
/// </summary>
public sealed class GhCliSecretProviderTests : IDisposable
{
  private readonly TempDirectory _folder = new();
  private readonly FixedTimeProvider _time = new();
  private readonly Secrets _stored = new();

  public void Dispose() => _folder.Dispose();

  [Fact]
  public async Task GetSecretAsync_WhenGhIsSignedIn_ShouldReturnItsTokenForTheGitHost()
  {
    if (OperatingSystem.IsWindows())
    {
      return;
    }

    var provider = Provider(FakeGh("echo gho_fromgh"), new GitHubOptions { GitUrl = "https://github.example.test", GhUser = "lena" });

    Assert.Equal("gho_fromgh", await provider.GetSecretAsync("github-token"));
    Assert.Equal("auth token --hostname github.example.test --user lena", Arguments().Trim());
    Assert.Equal("gh", provider.LastSource);
    Assert.Equal(0, _stored.Reads);
  }

  [Fact]
  public async Task GetSecretAsync_WhenAskedAgainWithinTheCacheTime_ShouldNotRunGhAgain()
  {
    if (OperatingSystem.IsWindows())
    {
      return;
    }

    var provider = Provider(FakeGh("echo gho_fromgh"));
    await provider.GetSecretAsync("github-token");
    File.Delete(ArgumentsFile);

    await provider.GetSecretAsync("github-token");
    Assert.False(File.Exists(ArgumentsFile));

    _time.Advance(GhCliSecretProvider.CacheFor);
    await provider.GetSecretAsync("github-token");
    Assert.True(File.Exists(ArgumentsFile));
  }

  [Fact]
  public async Task GetSecretAsync_WhenGhIsNotSignedIn_ShouldUseTheStoredToken()
  {
    if (OperatingSystem.IsWindows())
    {
      return;
    }

    var provider = Provider(FakeGh("echo 'no oauth token found for github.com' >&2\nexit 1"));

    Assert.Equal("stored-github-token", await provider.GetSecretAsync("github-token"));
    Assert.Equal("stored github-token", provider.LastSource);
  }

  [Fact]
  public async Task GetSecretAsync_WhenGhIsMissing_ShouldUseTheStoredToken()
  {
    var provider = Provider(Path.Combine(_folder.Path, "no-such-gh"));

    Assert.Equal("stored-github-token", await provider.GetSecretAsync("github-token"));
  }

  [Fact]
  public async Task GetSecretAsync_WhenNeitherGhNorTheStoreHasAToken_ShouldSayHowToSignIn()
  {
    _stored.Missing = true;
    var provider = Provider(Path.Combine(_folder.Path, "no-such-gh"));

    var error = await Assert.ThrowsAsync<SecretNotFoundException>(() => provider.GetSecretAsync("github-token"));

    Assert.Equal("github-token", error.SecretName);
    Assert.Contains("gh auth login", error.Message);
  }

  [Fact]
  public async Task GetSecretAsync_WhenAnotherSecretIsAsked_ShouldNeverRunGh()
  {
    var provider = Provider(Path.Combine(_folder.Path, "no-such-gh"));

    Assert.Equal("stored-jira-token", await provider.GetSecretAsync("jira-token"));
    Assert.Null(provider.LastSource);
  }

  [Fact]
  public async Task GetSecretAsync_WhenGhPrintsSomethingThatIsNoToken_ShouldUseTheStoredToken()
  {
    if (OperatingSystem.IsWindows())
    {
      return;
    }

    var provider = Provider(FakeGh("echo 'two words'"));

    Assert.Equal("stored-github-token", await provider.GetSecretAsync("github-token"));
  }

  private string ArgumentsFile => Path.Combine(_folder.Path, "arguments");

  private string Arguments() => File.ReadAllText(ArgumentsFile);

  private GhCliSecretProvider Provider(string gh, GitHubOptions? options = null)
  {
    options ??= new GitHubOptions();
    options.GhPath = gh;
    return new GhCliSecretProvider(_stored, options, _time);
  }

  private string FakeGh(string body)
  {
    var script = Path.Combine(_folder.Path, "gh");
    File.WriteAllText(script, $"#!/bin/sh\necho \"$@\" > '{ArgumentsFile}'\n{body}\n");
    if (!OperatingSystem.IsWindows())
    {
      File.SetUnixFileMode(script, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }

    return script;
  }

  private sealed class Secrets : ISecretProvider
  {
    public bool Missing { get; set; }

    public int Reads { get; private set; }

    public Task<string> GetSecretAsync(string name, CancellationToken ct = default)
    {
      Reads++;
      return Missing ? throw new SecretNotFoundException(name) : Task.FromResult("stored-" + name);
    }
  }
}
