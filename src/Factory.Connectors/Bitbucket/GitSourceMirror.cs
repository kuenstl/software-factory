using Factory.Core.Ports;

namespace Factory.Connectors.Bitbucket;

/// <summary>
/// The production source mirror (ADR-0010, RISK-005): a clone of the Bitbucket repository at
/// <c>Factory:SourceRepository</c> that the orchestrator brings up to date before it hands out a
/// base commit. Executors and verification clone from it and never contact Bitbucket.
/// </summary>
/// <remarks>
/// Code an agent wrote runs as the same account and could change the mirror's <c>.git</c> folder
/// (RISK-001). So the token goes only to <c>clone</c> and <c>fetch</c>, through
/// <see cref="GitRunner"/>'s environment header; before every refresh the mirror's git config is
/// rewritten to a known one (no <c>insteadOf</c>, filters or fsmonitor an agent planted) and hooks
/// never run; a <c>.git</c> that is not a folder, or a folder left over from a broken clone, is
/// removed and cloned again.
/// </remarks>
/// <param name="remoteUrl">The clone URL (<see cref="BitbucketClient.CloneUrl"/>); a local path in tests.</param>
/// <param name="token">Reads the token per refresh; returns <c>null</c> for a remote that needs none.</param>
public sealed class GitSourceMirror(string remoteUrl, Func<CancellationToken, Task<string?>> token, string folder, GitAuth? auth = null) : ISourceMirror
{
  /// <summary>The whole git config of the mirror; anything else in it is dropped at every refresh.</summary>
  internal const string KnownConfig = "[core]\n\trepositoryformatversion = 0\n\tfilemode = true\n\tbare = false\n\tlogallrefupdates = true\n\tfsmonitor = false\n";

  private readonly SemaphoreSlim _gate = new(1, 1);

  public string Folder { get; } = Path.GetFullPath(folder);

  private string GitFolder => Path.Combine(Folder, ".git");

  // Hooks are looked up in a folder that never exists, and filters, fsmonitor and rewrites are off for every command.
  private string[] Safe => ["-c", "core.hooksPath=" + Path.Combine(GitFolder, "factory-no-hooks"), "-c", "core.fsmonitor=false"];

  public async Task<SourceSnapshot> RefreshAsync(string branch, CancellationToken ct = default)
  {
    GitCliPusher.RequireBranchName(branch);
    await _gate.WaitAsync(ct);
    try
    {
      var secret = await token(ct);
      if (!Directory.Exists(GitFolder))
      {
        // Nothing, a broken clone, or a .git file pointing elsewhere: start again.
        if (Directory.Exists(Folder))
        {
          GitCliPusher.DeleteFolder(Folder);
        }

        var parent = Path.GetDirectoryName(Folder)!;
        Directory.CreateDirectory(parent);
        await new GitRunner(parent, secret, auth).RunAsync(ct, [.. Safe, "clone", "--quiet", "--no-checkout", "--", remoteUrl, Folder]);
      }

      await File.WriteAllTextAsync(Path.Combine(GitFolder, "config"), KnownConfig, ct);
      // The remote is fetched by URL, so a changed setting takes effect and the config holds no secret.
      await new GitRunner(Folder, secret, auth).RunAsync(ct, [.. Safe, "fetch", "--quiet", "--prune", "--", remoteUrl, $"+refs/heads/{branch}:refs/remotes/origin/{branch}"]);
      var local = new GitRunner(Folder, token: null);
      await local.RunAsync(ct, [.. Safe, "checkout", "--quiet", "--force", "-B", branch, $"refs/remotes/origin/{branch}"]);
      await local.RunAsync(ct, [.. Safe, "clean", "-ffdxq"]);
      return new SourceSnapshot(Folder, (await local.RunAsync(ct, [.. Safe, "rev-parse", "HEAD"])).Trim());
    }
    finally
    {
      _gate.Release();
    }
  }

  public async Task<SourceSnapshot?> PeekAsync(CancellationToken ct = default)
  {
    if (!Directory.Exists(GitFolder))
    {
      return null;
    }

    await _gate.WaitAsync(ct);
    try
    {
      return new SourceSnapshot(Folder, (await new GitRunner(Folder, token: null).RunAsync(ct, [.. Safe, "rev-parse", "HEAD"])).Trim());
    }
    catch (InvalidOperationException)
    {
      return null; // cloned but nothing checked out yet
    }
    finally
    {
      _gate.Release();
    }
  }
}
