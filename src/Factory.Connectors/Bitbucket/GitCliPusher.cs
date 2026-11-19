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

  private static void RequireBranchName(string name)
  {
    // Rejects option-like names ("-x") and anything git would not accept as a branch.
    if (!BranchName().IsMatch(name) || name.Contains("..", StringComparison.Ordinal) || name.EndsWith(".lock", StringComparison.Ordinal) || name.EndsWith('/'))
    {
      throw new ArgumentException($"'{name}' is not an allowed branch name");
    }
  }

  private static void DeleteFolder(string folder)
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

  private sealed class GitRunner(string folder, string? token)
  {
    public async Task<string> RunAsync(CancellationToken ct, params string[] args) =>
      await TryAsync(ct, args) is { } error
        ? throw new InvalidOperationException($"git {args[0]} failed: {error}")
        : _lastOutput;

    private string _lastOutput = "";
    private string _lastRawError = "";

    /// <summary>Whether the last failed command's unmasked output contains <paramref name="text"/>.</summary>
    public bool LastErrorContains(string text) => _lastRawError.Contains(text, StringComparison.Ordinal);

    /// <returns><c>null</c> on success, otherwise git's error output (token masked).</returns>
    public async Task<string?> TryAsync(CancellationToken ct, params string[] args)
    {
      var start = new ProcessStartInfo("git")
      {
        WorkingDirectory = folder,
        RedirectStandardOutput = true,
        RedirectStandardError = true,
        UseShellExecute = false,
      };
      foreach (var arg in args)
      {
        start.ArgumentList.Add(arg);
      }

      start.Environment["GIT_TERMINAL_PROMPT"] = "0";
      if (!string.IsNullOrEmpty(token))
      {
        start.Environment["GIT_CONFIG_COUNT"] = "1";
        start.Environment["GIT_CONFIG_KEY_0"] = "http.extraHeader";
        start.Environment["GIT_CONFIG_VALUE_0"] = "Authorization: Bearer " + token;
      }

      using var process = Process.Start(start) ?? throw new InvalidOperationException("git could not be started; is it installed on the orchestrator?");
      var stdout = process.StandardOutput.ReadToEndAsync(ct);
      var stderr = process.StandardError.ReadToEndAsync(ct);
      await process.WaitForExitAsync(ct);
      _lastOutput = await stdout;
      _lastRawError = (await stderr + _lastOutput).Trim();
      return process.ExitCode == 0 ? null : Mask(_lastRawError);
    }

    private string Mask(string text) => string.IsNullOrEmpty(token) ? text : text.Replace(token, "***", StringComparison.Ordinal);
  }
}
