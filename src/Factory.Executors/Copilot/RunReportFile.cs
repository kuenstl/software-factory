using Factory.Core.Execution;

namespace Factory.Executors.Copilot;

/// <summary>
/// Reads the run report the agent writes to <c>.factory/run-report.md</c>:
/// <c>## Summary</c> (text), <c>## Open questions</c>, <c>## Steps taken</c> and <c>## Changes</c> (bullet lists).
/// </summary>
internal static class RunReportFile
{
  public const string RelativePath = ToolPolicy.FactoryFolder + "/run-report.md";

  /// <summary>Instructions appended to every prompt so the agent knows where its files are.</summary>
  public const string Protocol = """


    ---
    Factory run protocol (from the orchestrator):
    - The bundle (task.md, spec.md, plan.md, impact-files.txt, run.json, skills/, features/) is in `.factory/bundle/`. It is read-only.
    - Write your run report to `.factory/run-report.md` with exactly these sections:
     `## Summary` (one paragraph), `## Open questions` (bullets, or "- None"), `## Steps taken` (bullets),
     `## Changes` (one bullet per file you changed: "- `path/to/file`: why you changed it").
    - Explore the repository with your read and search tools, not with shell commands: a shell command the run type does not allow, or one that chains, pipes or redirects commands, is refused.
    - Do not commit; the orchestrator collects your changes.
    """;

  /// <summary>The longest run report read; the rest is cut (it becomes a pull request description).</summary>
  public const int MaxLength = 64 * 1024;

  /// <summary>
  /// Reads the run report. A report that is, or lies in a folder that is, a symbolic link is not
  /// read: the agent's code could point it at a file of the orchestrator, whose text would then be
  /// published in the pull request (ADR-0018).
  /// </summary>
  public static RunReport Read(string workspace)
  {
    var root = Path.GetFullPath(workspace).TrimEnd(Path.DirectorySeparatorChar);
    var path = Path.Combine(root, RelativePath);
    if (!File.Exists(path))
    {
      return Parse(null);
    }

    if (ThroughLink(root, path))
    {
      return new RunReport("The run report was a symbolic link and was not read.", [], []);
    }

    using var reader = new StreamReader(path);
    var buffer = new char[MaxLength];
    var read = reader.ReadBlock(buffer, 0, MaxLength);
    return Parse(new string(buffer, 0, read));
  }

  private static bool ThroughLink(string root, string path)
  {
    for (var current = path; current is not null && current.Length > root.Length; current = Path.GetDirectoryName(current))
    {
      FileSystemInfo entry = Directory.Exists(current) ? new DirectoryInfo(current) : new FileInfo(current);
      if (entry.LinkTarget is not null)
      {
        return true;
      }
    }

    return new DirectoryInfo(root).LinkTarget is not null;
  }

  /// <summary>Reads a run report's text; <c>null</c> when the agent wrote none.</summary>
  public static RunReport Parse(string? text)
  {
    if (text is null)
    {
      return new RunReport("The agent wrote no run report.", [], []);
    }

    var sections = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
    List<string>? current = null;
    foreach (var raw in text.Replace("\r", "").Split('\n'))
    {
      var line = raw.TrimEnd();
      if (line.StartsWith("## ", StringComparison.Ordinal))
      {
        current = sections[line[3..].Trim()] = [];
      }
      else if (current is not null && line.Trim().Length > 0)
      {
        current.Add(line.Trim());
      }
    }

    static List<string> Bullets(List<string>? lines) => (lines ?? [])
      .Where(l => l.StartsWith("- ", StringComparison.Ordinal) || l.StartsWith("* ", StringComparison.Ordinal))
      .Select(l => l[2..].Trim())
      .Where(l => !string.Equals(l, "None", StringComparison.OrdinalIgnoreCase) && !string.Equals(l, "None.", StringComparison.OrdinalIgnoreCase))
      .ToList();

    var summary = string.Join(' ', sections.GetValueOrDefault("Summary") ?? []);
    var changes = Bullets(sections.GetValueOrDefault("Changes")).Select(ChangeOf).OfType<ChangeNote>().ToList();
    return new RunReport(summary.Length == 0 ? "The run report has no summary." : summary, Bullets(sections.GetValueOrDefault("Open questions")), Bullets(sections.GetValueOrDefault("Steps taken")), changes);
  }

  /// <summary>
  /// One bullet of <c>## Changes</c> (REQ-4gb8 AC1): <c>`path`: why</c> or <c>path: why</c>; <c>null</c> without a
  /// path or a reason. Which paths count is decided later, against the patch (<c>ChangeNotes.Of</c>).
  /// </summary>
  internal static ChangeNote? ChangeOf(string bullet)
  {
    string path, why;
    if (bullet.StartsWith('`'))
    {
      var close = bullet.IndexOf('`', 1);
      if (close < 0)
      {
        return null;
      }

      path = bullet[1..close];
      why = bullet[(close + 1)..].TrimStart().TrimStart(':', '-', '—', '–').Trim();
    }
    else
    {
      var colon = bullet.IndexOf(": ", StringComparison.Ordinal);
      if (colon < 0)
      {
        return null;
      }

      path = bullet[..colon];
      why = bullet[(colon + 2)..].Trim();
    }

    path = path.Trim();
    return path.Length == 0 || why.Length == 0 ? null : new ChangeNote(path, why);
  }
}
