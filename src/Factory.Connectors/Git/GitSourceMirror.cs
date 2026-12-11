using Factory.Core.Ports;
using Factory.Core.Secrets;

namespace Factory.Connectors.Git;

/// <summary>
/// The orchestrator's local copy of the repository the agents change (REQ-021, ADR-0023), on
/// Bitbucket or GitHub (REQ-032). Before every run
/// and review it fetches the base branch with the orchestrator's source control token and checks the
/// working tree out at that commit, so executors, verification and the refinement agent read the
/// current code without a token. The folder holds nothing but the mirror: local changes are
/// thrown away on the next refresh.
/// </summary>
/// <param name="remoteUrl">The clone URL (e.g. <c>BitbucketClient.CloneUrl</c>), or a local path in tests.</param>
/// <param name="folder">The mirror folder (<c>&lt;DataDirectory&gt;/mirror</c>).</param>
/// <param name="system">The system named in error messages, e.g. <c>Bitbucket</c>.</param>
public sealed class GitSourceMirror(string remoteUrl, string folder, ISecretProvider secrets, GitConnectorOptions options, string system) : ISourceMirror
{
  // One refresh at a time; a new hold waits while a refresh runs, so a waiting refresh is not starved.
  private readonly SemaphoreSlim _gate = new(1, 1);
  private readonly WorkingTreeHolds _holds = new();

  public async Task<SourceSnapshot> RefreshAsync(string branch, CancellationToken ct = default)
  {
    GitCliPusher.RequireBranchName(branch);
    await _gate.WaitAsync(ct);
    try
    {
      // The refinement agent may be reading the working tree (REQ-002 AC24); it is not changed under it.
      await _holds.Released.WaitAsync(ct);
      var token = await secrets.GetSecretAsync(options.TokenSecret, ct);
      var git = new GitRunner(folder, remoteUrl, token, options);
      if (!Directory.Exists(Path.Combine(folder, ".git")))
      {
        Directory.CreateDirectory(folder);
        await git.RunAsync(ct, "init", "--quiet");
      }

      // The working tree stays detached, so the fetch may update refs/heads/<branch> itself.
      if (await git.TryAsync(ct, "fetch", "--quiet", "--prune", "--no-tags", remoteUrl, $"+refs/heads/{branch}:refs/heads/{branch}") is { } fetchError)
      {
        throw new InvalidOperationException($"The source mirror cannot fetch {branch} from {system}: {fetchError}");
      }

      var commit = (await git.RunAsync(ct, "rev-parse", "--verify", $"refs/heads/{branch}^{{commit}}")).Trim();
      await git.RunAsync(ct, "checkout", "--quiet", "--force", "--detach", commit);
      await git.RunAsync(ct, "clean", "--quiet", "-d", "--force", "-x");
      return new SourceSnapshot(folder, commit);
    }
    finally
    {
      _gate.Release();
    }
  }

  public async Task<IAsyncDisposable> HoldAsync(CancellationToken ct = default)
  {
    await _gate.WaitAsync(ct);
    try
    {
      return _holds.Take();
    }
    finally
    {
      _gate.Release();
    }
  }
}
