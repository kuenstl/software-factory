namespace Factory.Executors.Copilot;

/// <summary>
/// Reads the run report the agent writes to <c>.factory/run-report.md</c>:
/// <c>## Summary</c> (text), <c>## Open questions</c> and <c>## Steps taken</c> (bullet lists).
/// </summary>
internal static class RunReportFile
{
  public const string RelativePath = ToolPolicy.FactoryFolder + "/run-report.md";

  /// <summary>Instructions appended to every prompt so the agent knows where its files are.</summary>
  public const string Protocol = """


    ---
    Factory run protocol (from the orchestrator):
    - The bundle (task.md, spec.md, impact-files.txt, run.json, skills/) is in `.factory/bundle/`. It is read-only.
    - Write your run report to `.factory/run-report.md` with exactly these sections:
     `## Summary` (one paragraph), `## Open questions` (bullets, or "- None"), `## Steps taken` (bullets).
    - Do not commit; the orchestrator collects your changes.
    """;

  public static (string Summary, IReadOnlyList<string> OpenQuestions, IReadOnlyList<string> Steps) Read(string workspace)
  {
    var path = Path.Combine(workspace, RelativePath);
    return Parse(File.Exists(path) ? File.ReadAllText(path) : null);
  }

  /// <summary>Reads a run report's text; <c>null</c> when the agent wrote none.</summary>
  public static (string Summary, IReadOnlyList<string> OpenQuestions, IReadOnlyList<string> Steps) Parse(string? text)
  {
    if (text is null)
    {
      return ("The agent wrote no run report.", [], []);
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
    return (summary.Length == 0 ? "The run report has no summary." : summary, Bullets(sections.GetValueOrDefault("Open questions")), Bullets(sections.GetValueOrDefault("Steps taken")));
  }
}
