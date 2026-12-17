using System.Text;

namespace Factory.Web.Hosting;

/// <summary>
/// Keeps each run's trajectory (the agent's steps as JSON lines) in <c>run-&lt;id&gt;.jsonl</c> under one
/// folder, readable by the factory's account only (QUAL-010), so a run's page can show what the agent did (REQ-006 AC9).
/// </summary>
public sealed class TrajectoryStore(string root)
{
  /// <summary>How many of the last lines a run's page shows (REQ-006 business rules).</summary>
  public const int ShownLines = 200;

  /// <summary>The longest line kept; the rest of a line is cut, so one tool output cannot fill the page.</summary>
  public const int MaxLineLength = 4000;

  public string Root { get; } = Path.GetFullPath(root);

  /// <summary>Writes the trajectory of a run, replacing an older one.</summary>
  /// <returns>The file's path; <c>null</c> when the trajectory is empty.</returns>
  public string? Write(int runId, IReadOnlyList<string> lines)
  {
    if (lines.Count == 0)
    {
      return null;
    }

    Directory.CreateDirectory(Root);
    var path = Path.Combine(Root, $"run-{runId}.jsonl");
    File.Delete(path);
    var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
    if (!OperatingSystem.IsWindows())
    {
      options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
    }

    using var writer = new StreamWriter(path, new UTF8Encoding(false), options);
    foreach (var line in lines)
    {
      writer.Write(line.ReplaceLineEndings(" "));
      writer.Write('\n');
    }

    return path;
  }

  /// <summary>Removes the trajectory of a run (REQ-h8t7).</summary>
  /// <returns>The bytes removed; 0 when the run has no trajectory.</returns>
  public long Remove(int runId)
  {
    var file = new FileInfo(Path.Combine(Root, $"run-{runId}.jsonl"));
    if (!file.Exists)
    {
      return 0;
    }

    var bytes = file.Length;
    file.Delete();
    return bytes;
  }

  /// <summary>The last <paramref name="max"/> lines of a stored trajectory, each cut at <see cref="MaxLineLength"/>.</summary>
  /// <returns>The lines and how many the file holds; none when the path is <c>null</c>, outside the store or gone.</returns>
  public (IReadOnlyList<string> Lines, int Total) ReadTail(string? path, int max = ShownLines)
  {
    if (path is null)
    {
      return ([], 0);
    }

    var full = Path.GetFullPath(path);
    if (!full.StartsWith(Root + Path.DirectorySeparatorChar, StringComparison.Ordinal) || !File.Exists(full))
    {
      return ([], 0);
    }

    var all = File.ReadLines(full).Where(l => l.Length > 0).ToList();
    var tail = all.Skip(Math.Max(0, all.Count - max)).Select(l => l.Length <= MaxLineLength ? l : l[..MaxLineLength] + "…").ToList();
    return (tail, all.Count);
  }
}
