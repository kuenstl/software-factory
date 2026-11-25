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
public sealed partial class GitCliPusher(BitbucketOptions options) : IGitPusher
{
  public async Task<string> PushAsync(string remoteUrl, string? token, string branch, string baseBranch, string patch, string commitMessage, CancellationToken ct)
  {
    RequireBranchName(branch);
    RequireBranchName(baseBranch);
    var folder = Directory.CreateTempSubdirectory("factory-push-").FullName;
    try
    {
      var git = new GitRunner(folder, token);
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

      await git.RunAsync(ct, "-c", $"user.name={options.CommitterName}", "-c", $"user.email={options.CommitterEmail}", "commit", "--quiet", "-m", commitMessage);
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
}
