using Factory.Core.Review;
using Factory.Executors.Copilot;

namespace Factory.Executors.Verification;

/// <summary>
/// Checks a pull request against the base branch's head with <c>git merge-tree</c> in a clean clone of the
/// local source mirror (REQ-s7r2 AC2). Git runs isolated (<see cref="ProcessRunner"/>); nothing is pushed.
/// </summary>
public sealed class GitMainCheck : IMainCheck
{
  // A fixed identity for the throwaway commit; the clone is removed afterwards (REQ-s7r2 business rules).
  private static readonly string[] Identity = ["-c", "user.name=factory", "-c", "user.email=factory@localhost", "-c", "commit.gpgsign=false"];

  public async Task<MainCheck> CheckAsync(string sourceRepository, string baseCommit, string mainCommit, string patch, string directory, CancellationToken ct = default)
  {
    var parent = Path.GetDirectoryName(Path.GetFullPath(directory))!;
    Directory.CreateDirectory(parent);
    await ProcessRunner.GitAsync(parent, ct, "clone", "--quiet", "--no-hardlinks", "--no-checkout", "--", sourceRepository, directory);

    if (await GitAsync(directory, ct, "cat-file", "-e", baseCommit + "^{commit}") is not { ExitCode: 0 })
    {
      return MainCheck.NotChecked(mainCommit, $"The base commit {Short(baseCommit)} is not in the source mirror");
    }

    var behind = await GitAsync(directory, ct, "rev-list", "--count", $"{baseCommit}..{mainCommit}");
    if (behind.ExitCode != 0 || !int.TryParse(behind.StandardOutput.Trim(), out var commitsBehind))
    {
      return MainCheck.NotChecked(mainCommit, $"git could not count the commits since {Short(baseCommit)}");
    }

    if (commitsBehind == 0)
    {
      return MainCheck.From(mainCommit, 0, []);
    }

    await ProcessRunner.GitAsync(directory, ct, "checkout", "--quiet", "--detach", baseCommit);
    var patchFile = directory.TrimEnd(Path.DirectorySeparatorChar) + ".patch";
    await File.WriteAllTextAsync(patchFile, patch, ct);
    try
    {
      if (await GitAsync(directory, ct, "apply", "--index", "--whitespace=nowarn", patchFile) is not { ExitCode: 0 })
      {
        return MainCheck.NotChecked(mainCommit, $"The pull request's diff does not apply to its base commit {Short(baseCommit)}");
      }
    }
    finally
    {
      File.Delete(patchFile);
    }

    if (await GitAsync(directory, ct, [.. Identity, "commit", "--quiet", "--no-verify", "--allow-empty", "-m", "factory: pull request under check"]) is not { ExitCode: 0 })
    {
      return MainCheck.NotChecked(mainCommit, "git could not commit the pull request's diff");
    }

    // Exit code 0: merges cleanly; 1: conflicts; anything else: git could not merge at all.
    var merge = await GitAsync(directory, ct, "merge-tree", "--write-tree", "--name-only", "--no-messages", mainCommit, "HEAD");
    return merge.ExitCode switch
    {
      0 => MainCheck.From(mainCommit, commitsBehind, []),
      1 => MainCheck.From(mainCommit, commitsBehind, MainCheck.ConflictsIn(merge.StandardOutput)),
      _ => MainCheck.NotChecked(mainCommit, "git could not merge the pull request with the base branch: " + merge.Output.Trim()),
    };
  }

  private static Task<ProcessRunner.Result> GitAsync(string directory, CancellationToken ct, params string[] args) =>
    ProcessRunner.RunGitAsync(directory, args, TimeSpan.FromMinutes(2), ct);

  private static string Short(string commit) => commit.Length > 12 ? commit[..12] : commit;
}
