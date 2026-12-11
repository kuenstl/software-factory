using System.Text.RegularExpressions;

namespace Factory.Core.Bundles;

/// <summary>
/// Checks a bundle folder after it was built (REQ-011 AC5, QUAL-002): every
/// file present, <c>run.json</c> matching the run, and no trace of the
/// hidden scenarios.
/// </summary>
public static partial class BundleValidator
{
  /// <param name="hiddenScenarios">The contents of the ticket's hidden <c>.feature</c> files.</param>
  /// <returns>Every problem; empty when the bundle is valid.</returns>
  public static IReadOnlyList<string> Validate(string directory, RunManifest expected, IEnumerable<string> hiddenScenarios)
  {
    var problems = new List<string>();
    problems.AddRange(BundleFiles.RequiredFiles.Where(f => !File.Exists(Path.Combine(directory, f))).Select(f => $"{f} is missing"));
    if (!Directory.Exists(Path.Combine(directory, BundleFiles.Skills)))
    {
      problems.Add("skills/ is missing");
    }

    if (problems.Count > 0)
    {
      return problems;
    }

    var bundle = BundleFiles.Read(directory);
    var actual = bundle.Manifest;
    if ((actual.RunId, actual.TicketKey, actual.RunType, actual.PromptVersion) != (expected.RunId, expected.TicketKey, expected.RunType, expected.PromptVersion))
    {
      problems.Add($"run.json names run {actual.RunId} {actual.TicketKey} {actual.RunType} {actual.PromptVersion}, expected run {expected.RunId} {expected.TicketKey} {expected.RunType} {expected.PromptVersion}");
    }

    var files = Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories).ToList();
    // Visible feature files live in features/ (REQ-038); anywhere else a .feature file is suspect.
    var featureFolder = Path.GetFullPath(Path.Combine(directory, BundleFiles.Features));
    problems.AddRange(files
      .Where(f => f.EndsWith(".feature", StringComparison.OrdinalIgnoreCase)
        && !string.Equals(Path.GetDirectoryName(Path.GetFullPath(f)), featureFolder, StringComparison.Ordinal))
      .Select(f => $"{Path.GetRelativePath(directory, f)} is a .feature file outside {BundleFiles.Features}/; hidden scenarios never go into a bundle"));

    var fragments = hiddenScenarios.SelectMany(Fragments).Distinct().ToList();
    foreach (var file in files)
    {
      var text = Normalize(File.ReadAllText(file));
      if (fragments.Any(fragment => text.Contains(fragment, StringComparison.Ordinal)))
      {
        problems.Add($"{Path.GetRelativePath(directory, file)} contains a hidden scenario");
      }
    }

    return problems;
  }

  /// <summary>The whole feature file and each of its scenarios, normalised.</summary>
  internal static IEnumerable<string> Fragments(string feature)
  {
    yield return Normalize(feature);
    var lines = feature.Replace("\r", "").Split('\n');
    var starts = lines.Select((line, i) => (line, i)).Where(x => ScenarioLine().IsMatch(x.line)).Select(x => x.i).ToList();
    for (var n = 0; n < starts.Count; n++)
    {
      var end = n + 1 < starts.Count ? starts[n + 1] : lines.Length;
      var block = Normalize(string.Join('\n', lines[starts[n]..end]));
      if (block.Length > 0)
      {
        yield return block;
      }
    }
  }

  // Case and whitespace do not hide a copied scenario.
  private static string Normalize(string text) => Whitespace().Replace(text, " ").Trim().ToLowerInvariant();

  [GeneratedRegex(@"\s+")]
  private static partial Regex Whitespace();

  [GeneratedRegex(@"^\s*(Scenario|Scenario Outline|Example)\s*:", RegexOptions.IgnoreCase)]
  private static partial Regex ScenarioLine();
}
