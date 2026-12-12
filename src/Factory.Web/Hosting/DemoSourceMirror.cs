using Factory.Connectors.Fakes;
using Factory.Core.Ports;
using Factory.Core.Secrets;
using Factory.Executors.Copilot;

namespace Factory.Web.Hosting;

/// <summary>
/// Demo mode's source repository (ADR-0010): a git copy of the configured
/// folder (samples/demo-repo) under the data directory, created once.
/// Outside demo mode the <see cref="Factory.Connectors.Git.GitSourceMirror"/> fetches it from Bitbucket or GitHub (REQ-021).
/// A factory branch the in-memory source control holds (<paramref name="branches"/>) is built here as real
/// commits when it is asked for, so a review fix run starts from the pull request's head (REQ-nj7d AC9, ADR-wkm7).
/// </summary>
/// <param name="branches">The commits of a branch the in-memory source control holds; <c>null</c> for the base branch.</param>
public sealed class DemoSourceMirror(string folder, string mirror, Func<string, BranchCommits?>? branches = null) : ISourceMirror
{
  private readonly SemaphoreSlim _gate = new(1, 1);

  public async Task<SourceSnapshot> RefreshAsync(string branch, CancellationToken ct = default)
  {
    await _gate.WaitAsync(ct);
    try
    {
      if (branches?.Invoke(branch) is { } commits)
      {
        RequireCreated();
        var head = await BuildAsync(commits, ct, async (_, last) =>
        {
          await Git(mirror, ct, "update-ref", $"refs/heads/{branch}", last);
          return last;
        });
        return new SourceSnapshot(mirror, head);
      }

      await CreateOnceAsync(branch, ct);
      return new SourceSnapshot(mirror, (await Git(mirror, ct, "rev-parse", "HEAD")).Trim());
    }
    finally
    {
      _gate.Release();
    }
  }

  /// <summary>
  /// The combined diff of a branch's commits against its base commit: what a pull request with a review fix
  /// shows (<see cref="InMemoryBitbucket"/>'s <c>combine</c>).
  /// </summary>
  public async Task<string> CombineAsync(BranchCommits commits, CancellationToken ct = default)
  {
    await _gate.WaitAsync(ct);
    try
    {
      RequireCreated();
      return await BuildAsync(commits, ct, async (worktree, _) =>
        await Git(worktree, ct, "diff", "--binary", "--no-ext-diff", "--no-textconv", "--no-color", commits.BaseCommit ?? "HEAD~" + commits.Patches.Count, "HEAD"));
    }
    finally
    {
      _gate.Release();
    }
  }

  // A factory branch was pushed by a run, which created the mirror from the base branch first.
  private void RequireCreated()
  {
    if (!Directory.Exists(Path.Combine(mirror, ".git")))
    {
      throw new InvalidOperationException("The demo source mirror has no base branch yet");
    }
  }

  private async Task CreateOnceAsync(string branch, CancellationToken ct)
  {
    if (Directory.Exists(Path.Combine(mirror, ".git")))
    {
      return;
    }

    Copy(folder, mirror);
    await Git(mirror, ct, "init", "--quiet", "--initial-branch", branch);
    await Git(mirror, ct, "add", "-A");
    await Commit(mirror, ct, "Demo repository");
  }

  // Applies each patch as one commit on a detached worktree at the base commit, then lets `use` read the result.
  private async Task<string> BuildAsync(BranchCommits commits, CancellationToken ct, Func<string, string, Task<string>> use)
  {
    var worktree = mirror + ".branch";
    NightRunner.DeleteQuietly(worktree);
    await Git(mirror, ct, "worktree", "prune");
    var start = commits.BaseCommit ?? (await Git(mirror, ct, "rev-parse", "HEAD")).Trim();
    await Git(mirror, ct, "worktree", "add", "--quiet", "--detach", worktree, start);
    try
    {
      foreach (var (patch, index) in commits.Patches.Select((p, i) => (p, i)))
      {
        var file = worktree + ".patch";
        await File.WriteAllTextAsync(file, patch, ct);
        await Git(worktree, ct, "apply", "--index", file);
        File.Delete(file);
        await Commit(worktree, ct, $"Commit {index + 1} of the branch");
      }

      return await use(worktree, (await Git(worktree, ct, "rev-parse", "HEAD")).Trim());
    }
    finally
    {
      await Git(mirror, ct, "worktree", "remove", "--force", worktree);
    }
  }

  private static Task<string> Commit(string dir, CancellationToken ct, string message) =>
    Git(dir, ct, "-c", "user.name=Software Factory", "-c", "user.email=software-factory@localhost", "commit", "--quiet", "--no-verify", "-m", message);

  private static async Task<string> Git(string dir, CancellationToken ct, params string[] args)
  {
    // Isolated (ADR-0018): agent code running as this account may have written ~/.gitconfig.
    var start = GitIsolation.StartInfo(dir, args, scrubSecrets: true);

    using var process = System.Diagnostics.Process.Start(start)!;
    var output = process.StandardOutput.ReadToEndAsync(ct);
    var error = process.StandardError.ReadToEndAsync(ct);
    await process.WaitForExitAsync(ct);
    return process.ExitCode == 0 ? await output : throw new InvalidOperationException($"git {args[0]} failed: {await error}");
  }

  private static void Copy(string from, string to)
  {
    foreach (var file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
    {
      var relative = Path.GetRelativePath(from, file);
      if (relative.Split(Path.DirectorySeparatorChar).Any(p => p is "bin" or "obj" or ".git"))
      {
        continue;
      }

      Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(to, relative))!);
      File.Copy(file, Path.Combine(to, relative));
    }
  }
}
