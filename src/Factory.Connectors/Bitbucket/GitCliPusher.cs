using System.Diagnostics;
using System.Text.RegularExpressions;

namespace Factory.Connectors.Bitbucket;

/// <summary>
/// Pushes with the <c>git</c> command line in a throw-away folder: fetch the
/// base branch (depth 1), apply the patch, commit, push to a new branch.
/// The token reaches git through <c>GIT_CONFIG_*</c> environment variables as
/// <c>http.extraHeader</c>, the form Bitbucket documents for HTTP access
/// tokens, so it never appears in a process argument list. The push uses
/// <c>--force-with-lease=&lt;ref&gt;:</c> with an empty expected value, so an
/// existing branch is never overwritten.
/// </summary>
public sealed partial class GitCliPusher(string committerName, string committerEmail, GitAuth auth) : IGitPusher
{
  public GitCliPusher(BitbucketOptions options)
    : this(options.CommitterName, options.CommitterEmail, GitAuth.Bearer)
  {
  }

  public async Task<string> PushAsync(string remoteUrl, string? token, string branch, string baseBranch, string patch, string commitMessage, CancellationToken ct)
  {
    RequireBranchName(branch);
    RequireBranchName(baseBranch);
    var folder = Directory.CreateTempSubdirectory("factory-push-").FullName;
    try
    {
      var git = new GitRunner(folder, token, auth);
      await git.RunAsync(ct, "init", "--quiet");
      if (await git.TryAsync(ct, "fetch", "--quiet", "--depth=1", remoteUrl, $"refs/heads/{baseBranch}") is { } fetchError)
      {
        throw new InvalidOperationException($"Base branch {baseBranch} cannot be fetched: {fetchError}");
      }

      await git.RunAsync(ct, "checkout", "--quiet", "FETCH_HEAD");
      var patchFile = Path.Combine(folder, ".git", "factory.patch");
      await File.WriteAllTextAsync(patchFile, patch, ct);
      if (await git.TryAsync(ct, "apply", "--index", patchFile) is { } applyError)
      {
        throw new InvalidOperationException($"The patch does not apply to {baseBranch}: {applyError}");
      }

      await git.RunAsync(ct, "-c", $"user.name={committerName}", "-c", $"user.email={committerEmail}", "commit", "--quiet", "-m", commitMessage);
      var commit = (await git.RunAsync(ct, "rev-parse", "HEAD")).Trim();
      if (await git.TryAsync(ct, "push", "--quiet", "--porcelain", $"--force-with-lease=refs/heads/{branch}:", remoteUrl, $"HEAD:refs/heads/{branch}") is { } pushError)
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

  /// <summary>
  /// Pushes a new branch holding only <paramref name="files"/> (no history, no base), e.g. a bundle
  /// for a workflow run to check out. An existing branch is never overwritten.
  /// </summary>
  public async Task<string> PushFilesAsync(string remoteUrl, string? token, string branch, IReadOnlyDictionary<string, byte[]> files, string commitMessage, CancellationToken ct)
  {
    RequireBranchName(branch);
    var folder = Directory.CreateTempSubdirectory("factory-files-").FullName;
    try
    {
      var git = new GitRunner(folder, token, auth);
      await git.RunAsync(ct, "init", "--quiet");
      foreach (var (path, content) in files)
      {
        var full = Path.GetFullPath(Path.Combine(folder, path));
        if (!full.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.Ordinal))
        {
          throw new ArgumentException($"'{path}' is outside the branch");
        }

        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        await File.WriteAllBytesAsync(full, content, ct);
      }

      await git.RunAsync(ct, "add", "--all");
      await git.RunAsync(ct, "-c", $"user.name={committerName}", "-c", $"user.email={committerEmail}", "commit", "--quiet", "-m", commitMessage);
      if (await git.TryAsync(ct, "push", "--quiet", "--porcelain", $"--force-with-lease=refs/heads/{branch}:", remoteUrl, $"HEAD:refs/heads/{branch}") is { } pushError)
      {
        throw new InvalidOperationException(git.LastErrorContains("stale info") ? $"Branch {branch} already exists" : $"Push of {branch} failed: {pushError}");
      }

      return (await git.RunAsync(ct, "rev-parse", "HEAD")).Trim();
    }
    finally
    {
      DeleteFolder(folder);
    }
  }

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
}
