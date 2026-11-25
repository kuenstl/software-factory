using Factory.Core.Review;
using Factory.Executors.Copilot;

namespace Factory.Executors.Verification;

/// <summary>Reads the files a patch touches after <c>git apply</c> on a clean clone (REQ-007 AC8); never through a symbolic link.</summary>
public sealed class GitPatchedFiles : IPatchedFiles
{
  public async Task<IReadOnlyDictionary<string, string>> ReadAsync(string sourceRepository, string baseCommit, string patch, string directory, CancellationToken ct = default)
  {
    var parent = Path.GetDirectoryName(Path.GetFullPath(directory))!;
    Directory.CreateDirectory(parent);
    await ProcessRunner.GitAsync(parent, ct, "clone", "--quiet", "--no-hardlinks", "--", sourceRepository, directory);
    await ProcessRunner.GitAsync(directory, ct, "checkout", "--quiet", "--detach", baseCommit);
    var patchFile = directory.TrimEnd(Path.DirectorySeparatorChar) + ".patch";
    await File.WriteAllTextAsync(patchFile, patch, ct);
    var apply = await ProcessRunner.RunAsync(directory, "git", ["apply", "--whitespace=nowarn", patchFile], TimeSpan.FromMinutes(2), ct);
    if (apply.ExitCode != 0)
    {
      return new Dictionary<string, string>();
    }

    var root = Path.GetFullPath(directory).TrimEnd(Path.DirectorySeparatorChar);
    var files = new Dictionary<string, string>(StringComparer.Ordinal);
    foreach (var path in DiffHunks.Parse(patch).Select(h => h.FilePath).Distinct())
    {
      var full = Path.GetFullPath(Path.Combine(root, path));
      if (full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.Ordinal) && File.Exists(full) && !ThroughLink(root, full))
      {
        files[path] = await File.ReadAllTextAsync(full, ct);
      }
    }

    return files;
  }

  // A patch can create a symbolic link; reading through one would show the reviewer a file of the orchestrator.
  private static bool ThroughLink(string root, string full)
  {
    for (var current = full; current is not null && current.Length > root.Length; current = Path.GetDirectoryName(current))
    {
      FileSystemInfo entry = Directory.Exists(current) ? new DirectoryInfo(current) : new FileInfo(current);
      if (entry.LinkTarget is not null)
      {
        return true;
      }
    }

    return false;
  }
}
