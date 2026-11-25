using System.Diagnostics;
using Factory.Core.Configuration;
using Factory.Core.Secrets;

namespace Factory.Web.Hosting;

/// <summary>
/// Asks git which commit of <c>factory/</c> is checked out (REQ-010 AC6): the
/// last commit that touched the folder, <c>-dirty</c> when it has
/// uncommitted changes, <c>unversioned</c> outside a git repository.
/// </summary>
public sealed class GitConfigVersionSource : IConfigVersionSource
{
  public async Task<string> GetVersionAsync(string directory, CancellationToken ct = default)
  {
    var commit = await GitAsync(directory, ct, "log", "-1", "--format=%H", "--", ".");
    if (string.IsNullOrWhiteSpace(commit))
    {
      return IConfigVersionSource.Unversioned;
    }

    var changes = await GitAsync(directory, ct, "status", "--porcelain", "--untracked-files=all", "--", ".");
    return commit.Trim() + (string.IsNullOrWhiteSpace(changes) ? "" : IConfigVersionSource.DirtySuffix);
  }

  // Returns git's output, or null when git fails (not a repository, git missing).
  private static async Task<string?> GitAsync(string directory, CancellationToken ct, params string[] args)
  {
    // Isolated (ADR-0018): agent code running as this account may have written ~/.gitconfig.
    var start = GitIsolation.StartInfo(directory, args, scrubSecrets: true);

    try
    {
      using var process = Process.Start(start);
      if (process is null)
      {
        return null;
      }

      var output = process.StandardOutput.ReadToEndAsync(ct);
      _ = process.StandardError.ReadToEndAsync(ct);
      await process.WaitForExitAsync(ct);
      return process.ExitCode == 0 ? await output : null;
    }
    catch (System.ComponentModel.Win32Exception)
    {
      return null; // git is not installed
    }
  }
}
