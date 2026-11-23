using Factory.Core.Ports;

namespace Factory.Connectors.Bitbucket;

/// <summary>
/// The production source mirror (ADR-0010, RISK-005): a clone of the Bitbucket repository at
/// <c>Factory:SourceRepository</c> that the orchestrator brings up to date before it hands out a
/// base commit. Executors and verification clone from it and never contact Bitbucket. Fetches use
/// the orchestrator's Bitbucket token through <see cref="GitRunner"/>; the token is never stored in
/// the mirror's git config.
/// </summary>
/// <param name="remoteUrl">The clone URL (<see cref="BitbucketClient.CloneUrl"/>); a local path in tests.</param>
/// <param name="token">Reads the token per refresh; returns <c>null</c> for a remote that needs none.</param>
public sealed class GitSourceMirror(string remoteUrl, Func<CancellationToken, Task<string?>> token, string folder) : ISourceMirror
{
  private readonly SemaphoreSlim _gate = new(1, 1);

  public string Folder { get; } = Path.GetFullPath(folder);

  public async Task<SourceSnapshot> RefreshAsync(string branch, CancellationToken ct = default)
  {
    GitCliPusher.RequireBranchName(branch);
    await _gate.WaitAsync(ct);
    try
    {
      var secret = await token(ct);
      if (!Directory.Exists(Path.Combine(Folder, ".git")))
      {
        var parent = Path.GetDirectoryName(Folder)!;
        Directory.CreateDirectory(parent);
        await new GitRunner(parent, secret).RunAsync(ct, "clone", "--quiet", "--no-checkout", "--", remoteUrl, Folder);
      }

      var git = new GitRunner(Folder, secret);
      // The remote is fetched by URL, so a changed setting takes effect and the config holds no secret.
      await git.RunAsync(ct, "fetch", "--quiet", "--prune", "--", remoteUrl, $"+refs/heads/{branch}:refs/remotes/origin/{branch}");
      // No hooks run in the mirror: a folder that does not exist works on Windows and Linux alike.
      await git.RunAsync(ct, "-c", "core.hooksPath=" + Path.Combine(Folder, ".git", "factory-no-hooks"), "checkout", "--quiet", "--force", "-B", branch, $"refs/remotes/origin/{branch}");
      await git.RunAsync(ct, "clean", "-ffdxq");
      return new SourceSnapshot(Folder, (await git.RunAsync(ct, "rev-parse", "HEAD")).Trim());
    }
    finally
    {
      _gate.Release();
    }
  }
}
