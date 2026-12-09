using Factory.Connectors.Git;

namespace Factory.Tests.Support;

/// <summary>An <see cref="IGitPusher"/> that remembers what it was asked to push and pushes nothing.</summary>
public sealed class RecordingPusher : IGitPusher
{
  public string? RemoteUrl { get; private set; }
  public string? Token { get; private set; }
  public string? Branch { get; private set; }
  public string? BaseBranch { get; private set; }
  public string? BaseCommit { get; private set; }

  public Task<string> PushAsync(string remoteUrl, string? token, string branch, string baseBranch, string? baseCommit, string patch, string commitMessage, CancellationToken ct)
  {
    (RemoteUrl, Token, Branch, BaseBranch, BaseCommit) = (remoteUrl, token, branch, baseBranch, baseCommit);
    return Task.FromResult("abc123");
  }
}
