using System.Globalization;
using System.Text;
using Factory.Core.Domain;

namespace Factory.Core.Ports;

/// <summary>
/// A second commit on a pushed branch that writes whole files (REQ-qj87 AC8, ADR-phw6): the acceptance scenarios and
/// their step definitions. A file that exists is overwritten; paths are repository-relative.
/// </summary>
public sealed record FilesCommit(string Message, IReadOnlyList<GeneratedFile> Files)
{
  /// <summary>The full path of a repository-relative path; one that leaves the folder or enters <c>.git</c> is refused.</summary>
  /// <exception cref="InvalidOperationException">The path is absolute, leaves <paramref name="root"/> or is under <c>.git</c>.</exception>
  public static string PathIn(string root, string relative)
  {
    var normal = relative.Replace('\\', '/');
    var top = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar);
    var full = Path.GetFullPath(Path.Combine(top, normal));
    if (Path.IsPathRooted(normal) || !full.StartsWith(top + Path.DirectorySeparatorChar, StringComparison.Ordinal)
        || normal.Split('/').Any(p => p.Equals(".git", StringComparison.OrdinalIgnoreCase)))
    {
      throw new InvalidOperationException($"{relative} is not a path inside the repository");
    }

    return full;
  }

  /// <summary>The commit as a unified diff of new files, for a pull request's diff view where nothing is checked out.</summary>
  public string AsNewFilesPatch()
  {
    var patch = new StringBuilder();
    foreach (var file in Files)
    {
      var lines = file.Content.Replace("\r\n", "\n", StringComparison.Ordinal).TrimEnd('\n').Split('\n');
      patch.Append(CultureInfo.InvariantCulture, $"diff --git a/{file.Path} b/{file.Path}\nnew file mode 100644\n--- /dev/null\n+++ b/{file.Path}\n@@ -0,0 +1,{lines.Length} @@\n");
      foreach (var line in lines)
      {
        patch.Append('+').Append(line).Append('\n');
      }
    }

    return patch.ToString();
  }
}
