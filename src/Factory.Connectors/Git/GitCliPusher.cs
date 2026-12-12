using System.Text.RegularExpressions;
using Factory.Core.Ports;
using Factory.Core.Secrets;

namespace Factory.Connectors.Git;

/// <summary>
/// Pushes with the <c>git</c> command line in a throw-away folder: fetch the
/// base branch, check out the verified base commit, apply the patch, commit,
/// and, when asked, write the acceptance files as a second commit (REQ-qj87 AC8), then push to a new branch. The token reaches git through <c>GIT_CONFIG_*</c>
/// environment variables as <c>http.&lt;remote&gt;.extraHeader</c>, in the form the system
/// documents (<see cref="GitConnectorOptions.GitAuthorization"/>), so it never appears in a process argument
/// list and is sent to the remote only. Git runs isolated (<see cref="GitIsolation"/>,
/// ADR-0018): no global or system configuration, no hooks, no redirects, so code that
/// wrote the account's <c>~/.gitconfig</c> never sees the token. The push uses
/// <c>--force-with-lease=&lt;ref&gt;:</c> with an empty expected value, so an
/// existing branch is never overwritten. A review fix (<see cref="PushCommitAsync"/>, ADR-wkm7) fetches the
/// pull request's branch, checks that its head is the commit the fix started from, commits on top and
/// pushes without force: a branch that moved meanwhile makes the push non-fast-forward, and the remote refuses it.
/// </summary>
public sealed partial class GitCliPusher(GitConnectorOptions options) : IGitPusher
{
  public async Task<string> PushAsync(string remoteUrl, string? token, string branch, string baseBranch, string? baseCommit, string patch, string commitMessage, CancellationToken ct, FilesCommit? files = null)
  {
    RequireBranchName(branch);
    RequireBranchName(baseBranch);
    if (baseCommit is not null && !CommitId().IsMatch(baseCommit))
    {
      throw new ArgumentException($"'{baseCommit}' is not a commit id");
    }

    var folder = Directory.CreateTempSubdirectory("factory-push-").FullName;
    try
    {
      var git = new GitRunner(folder, remoteUrl, token, options);
      await git.RunAsync(ct, "init", "--quiet");
      var depth = baseCommit is null ? 1 : Math.Max(1, options.BaseFetchDepth);
      if (await git.TryAsync(ct, "fetch", "--quiet", $"--depth={depth}", remoteUrl, $"refs/heads/{baseBranch}") is { } fetchError)
      {
        throw new InvalidOperationException($"Base branch {baseBranch} cannot be fetched: {fetchError}");
      }

      if (baseCommit is not null && await git.TryAsync(ct, "cat-file", "-e", baseCommit + "^{commit}") is not null)
      {
        throw new InvalidOperationException($"The verified base commit {baseCommit} is not among the last {depth} commits of {baseBranch}");
      }

      await git.RunAsync(ct, "checkout", "--quiet", "--detach", baseCommit ?? "FETCH_HEAD");
      var patchFile = Path.Combine(folder, ".git", "factory.patch");
      await File.WriteAllTextAsync(patchFile, patch, ct);
      if (await git.TryAsync(ct, "apply", "--index", patchFile) is { } applyError)
      {
        throw new InvalidOperationException($"The patch does not apply to {baseBranch}: {applyError}");
      }

      await CommitAsync(git, commitMessage, ct);
      if (files is { Files.Count: > 0 })
      {
        foreach (var file in files.Files)
        {
          var path = FilesCommit.PathIn(folder, file.Path);
          Directory.CreateDirectory(Path.GetDirectoryName(path)!);
          await File.WriteAllTextAsync(path, file.Content, ct);
          await git.RunAsync(ct, "add", "--", file.Path.Replace('\\', '/'));
        }

        await CommitAsync(git, files.Message, ct);
      }

      var commit = (await git.RunAsync(ct, "rev-parse", "HEAD")).Trim();
      if (await git.TryAsync(ct, "push", "--quiet", "--porcelain", "--no-verify", $"--force-with-lease=refs/heads/{branch}:", remoteUrl, $"HEAD:refs/heads/{branch}") is { } pushError)
      {
        // Classified on git's unmasked output: masking a short token could hide the words.
        throw new InvalidOperationException(git.LastErrorContains("stale info")
          ? $"Branch {branch} already exists"
          : $"Push of {branch} failed: {pushError}");
      }

      return commit;
    }
    finally
    {
      DeleteFolder(folder);
    }
  }

  private Task CommitAsync(GitRunner git, string message, CancellationToken ct) =>
    git.RunAsync(ct, "-c", $"user.name={options.CommitterName}", "-c", $"user.email={options.CommitterEmail}", "commit", "--quiet", "--no-verify", "-m", message);

  public async Task<string> PushCommitAsync(string remoteUrl, string? token, string branch, string expectedHead, string patch, string commitMessage, CancellationToken ct)
  {
    RequireBranchName(branch);
    if (!CommitId().IsMatch(expectedHead))
    {
      throw new ArgumentException($"'{expectedHead}' is not a commit id");
    }

    var folder = Directory.CreateTempSubdirectory("factory-push-").FullName;
    try
    {
      var git = new GitRunner(folder, remoteUrl, token, options);
      await git.RunAsync(ct, "init", "--quiet");
      if (await git.TryAsync(ct, "fetch", "--quiet", "--depth=1", remoteUrl, $"refs/heads/{branch}") is { } fetchError)
      {
        throw new InvalidOperationException($"Branch {branch} cannot be fetched: {fetchError}");
      }

      var head = (await git.RunAsync(ct, "rev-parse", "FETCH_HEAD")).Trim();
      if (!string.Equals(head, expectedHead, StringComparison.OrdinalIgnoreCase))
      {
        throw new InvalidOperationException($"The branch changed: {branch} is at {head}, not at {expectedHead} where the fix started");
      }

      await git.RunAsync(ct, "checkout", "--quiet", "--detach", "FETCH_HEAD");
      var patchFile = Path.Combine(folder, ".git", "factory.patch");
      await File.WriteAllTextAsync(patchFile, patch, ct);
      if (await git.TryAsync(ct, "apply", "--index", patchFile) is { } applyError)
      {
        throw new InvalidOperationException($"The patch does not apply to {branch}: {applyError}");
      }

      await CommitAsync(git, commitMessage, ct);
      var commit = (await git.RunAsync(ct, "rev-parse", "HEAD")).Trim();
      // No force: a branch that moved after the fetch is no longer an ancestor of the commit, and the remote refuses the push.
      if (await git.TryAsync(ct, "push", "--quiet", "--porcelain", "--no-verify", remoteUrl, $"HEAD:refs/heads/{branch}") is { } pushError)
      {
        throw new InvalidOperationException(git.LastErrorContains("non-fast-forward") || git.LastErrorContains("fetch first") || git.LastErrorContains("rejected")
          ? $"The branch changed: the push to {branch} was refused because it no longer ends at {expectedHead}"
          : $"Push to {branch} failed: {pushError}");
      }

      return commit;
    }
    finally
    {
      DeleteFolder(folder);
    }
  }

  /// <summary>Refuses option-like names and anything git would not accept as a branch.</summary>
  internal static void RequireBranchName(string name)
  {
    // Rejects option-like names ("-x") and anything git would not accept as a branch.
    if (!BranchName().IsMatch(name) || name.Contains("..", StringComparison.Ordinal) || name.EndsWith(".lock", StringComparison.Ordinal) || name.EndsWith('/'))
    {
      throw new ArgumentException($"'{name}' is not an allowed branch name");
    }
  }

  internal static void DeleteFolder(string folder)
  {
    try
    {
      foreach (var file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
      {
        File.SetAttributes(file, FileAttributes.Normal); // git marks pack files read-only on Windows
      }

      Directory.Delete(folder, recursive: true);
    }
    catch (IOException)
    {
    }
    catch (UnauthorizedAccessException)
    {
    }
  }

  [GeneratedRegex(@"^[A-Za-z0-9_][A-Za-z0-9._/-]*$")]
  private static partial Regex BranchName();

  [GeneratedRegex(@"^(?:[0-9a-f]{40}|[0-9a-f]{64})$")]
  private static partial Regex CommitId();
}
