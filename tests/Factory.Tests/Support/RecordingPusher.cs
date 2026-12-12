using Factory.Connectors.Git;
using Factory.Core.Ports;

namespace Factory.Tests.Support;

/// <summary>An <see cref="IGitPusher"/> that remembers what it was asked to push and pushes nothing.</summary>
public sealed class RecordingPusher : IGitPusher
{
  public string? RemoteUrl { get; private set; }
  public string? Token { get; private set; }
  public string? Branch { get; private set; }
  public string? BaseBranch { get; private set; }
  public string? BaseCommit { get; private set; }
  public FilesCommit? Files { get; private set; }

  public Task<string> PushAsync(string remoteUrl, string? token, string branch, string baseBranch, string? baseCommit, string patch, string commitMessage, CancellationToken ct, FilesCommit? files = null)
  {
    (RemoteUrl, Token, Branch, BaseBranch, BaseCommit, Files) = (remoteUrl, token, branch, baseBranch, baseCommit, files);
    return Task.FromResult("abc123");
  }

  /// <summary>The head a review fix commit was asked to go on (REQ-nj7d).</summary>
  public string? ExpectedHead { get; private set; }

  public Task<string> PushCommitAsync(string remoteUrl, string? token, string branch, string expectedHead, string patch, string commitMessage, CancellationToken ct)
  {
    (RemoteUrl, Token, Branch, ExpectedHead) = (remoteUrl, token, branch, expectedHead);
    return Task.FromResult("def456");
  }
}
