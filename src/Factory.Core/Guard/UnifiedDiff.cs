namespace Factory.Core.Guard;

/// <summary>One file of a unified diff: its paths and its added and removed lines.</summary>
/// <param name="OldPath">Path before, or <c>null</c> for a new file.</param>
/// <param name="NewPath">Path after, or <c>null</c> for a deleted file.</param>
public sealed record DiffFile(string? OldPath, string? NewPath, IReadOnlyList<string> Added, IReadOnlyList<string> Removed)
{
  /// <summary>The path to judge the file by.</summary>
  public string Path => NewPath ?? OldPath ?? "";

  public bool IsDeleted => NewPath is null;
}

/// <summary>Reads <c>git diff</c> output into files with added and removed lines.</summary>
public static class UnifiedDiff
{
  public static IReadOnlyList<DiffFile> Parse(string patch)
  {
    var files = new List<DiffFile>();
    string? oldPath = null, newPath = null;
    List<string>? added = null, removed = null;
    var inHunk = false;

    void Flush()
    {
      if (added is not null)
      {
        files.Add(new DiffFile(oldPath, newPath, added, removed!));
      }
    }

    foreach (var line in patch.Replace("\r", "").Split('\n'))
    {
      if (line.StartsWith("diff --git ", StringComparison.Ordinal))
      {
        Flush();
        var parts = line["diff --git ".Length..].Split(' ');
        oldPath = parts.Length > 0 ? Strip(parts[0]) : null;
        newPath = parts.Length > 1 ? Strip(parts[^1]) : null;
        added = [];
        removed = [];
        inHunk = false;
      }
      else if (added is null)
      {
        continue;
      }
      else if (line.StartsWith("--- ", StringComparison.Ordinal) && !inHunk)
      {
        oldPath = line[4..] == "/dev/null" ? null : Strip(line[4..]);
      }
      else if (line.StartsWith("+++ ", StringComparison.Ordinal) && !inHunk)
      {
        newPath = line[4..] == "/dev/null" ? null : Strip(line[4..]);
      }
      else if (line.StartsWith("deleted file mode", StringComparison.Ordinal))
      {
        newPath = null;
      }
      else if (line.StartsWith("new file mode", StringComparison.Ordinal))
      {
        oldPath = null;
      }
      else if (line.StartsWith("@@", StringComparison.Ordinal))
      {
        inHunk = true;
      }
      else if (inHunk && line.StartsWith('+'))
      {
        added.Add(line[1..]);
      }
      else if (inHunk && line.StartsWith('-'))
      {
        removed!.Add(line[1..]);
      }
    }

    Flush();
    return files;
  }

  private static string Strip(string path) =>
    path.StartsWith("a/", StringComparison.Ordinal) || path.StartsWith("b/", StringComparison.Ordinal) ? path[2..] : path;
}
