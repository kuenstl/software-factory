using System.Text.RegularExpressions;
using Factory.Tests.Support;

namespace Factory.Tests.Documentation;

/// <summary>
/// QUAL-008: requirement files, their index, the traceability matrix, the
/// Gherkin tags and the ADR index agree. Ported from agent-pipeline's
/// scripts/check-requirements-traceability.sh and check-adr-index.sh.
/// </summary>
public partial class DocumentationTests
{
  private static readonly string[] Lifecycle = ["Proposed", "Accepted", "Implemented", "Obsolete"];

  private static string Requirements(params string[] parts) => RepositoryRoot.Combine(["docs", "requirements", .. parts]);

  [Fact]
  public void RequirementFiles_WhenIndexed_ShouldHaveExactlyOneIndexRowWithTheSameStatus()
  {
    var rows = TableRows(Requirements("functional-requirements.md"), "REQ", statusColumn: 2);

    AssertSameStatuses(RequirementFiles(), rows, "functional-requirements.md");
  }

  [Fact]
  public void RequirementFiles_WhenTraced_ShouldHaveExactlyOneTraceabilityRowWithTheSameStatus()
  {
    var rows = TableRows(Requirements("traceability.md"), "REQ", statusColumn: 1);

    AssertSameStatuses(RequirementFiles(), rows, "traceability.md");
  }

  [Fact]
  public void QualityRequirements_WhenTraced_ShouldHaveExactlyOneTraceabilityRowWithTheSameStatus()
  {
    var defined = TableRows(Requirements("quality-requirements.md"), "QUAL", statusColumn: 2)
      .ToDictionary(r => r.Id, r => r.Status);
    var rows = TableRows(Requirements("traceability.md"), "QUAL", statusColumn: 1);

    AssertSameStatuses(defined, rows, "traceability.md");
  }

  [Fact]
  public void RequirementStatuses_WhenWritten_ShouldBeLifecycleStates()
  {
    var invalid = RequirementFiles().Where(r => !Lifecycle.Contains(r.Value) && !r.Value.StartsWith("Superseded by REQ-", StringComparison.Ordinal));

    Assert.Empty(invalid);
  }

  [Fact]
  public void FeatureTags_WhenTheyNameARequirement_ShouldNameAnExistingOne()
  {
    var known = RequirementFiles().Keys.ToHashSet();

    var unknown = FeatureTags().SelectMany(f => f.Value).Where(tag => !known.Contains(tag)).Distinct();

    Assert.Empty(unknown);
  }

  [Fact]
  public void ImplementedRequirements_WhenTraced_ShouldHaveATaggedGherkinFeature()
  {
    var tagged = FeatureTags().SelectMany(f => f.Value).ToHashSet();

    var untested = RequirementFiles().Where(r => r.Value == "Implemented" && !tagged.Contains(r.Key)).Select(r => r.Key);

    Assert.Empty(untested);
  }

  [Fact]
  public void AdrFiles_WhenIndexed_ShouldHaveExactlyOneIndexRowWithTheSameStatus()
  {
    var files = Directory.EnumerateFiles(RepositoryRoot.Combine("docs", "adr"), "*.md")
      .Select(Path.GetFileName)
      .Where(n => AdrFileName().IsMatch(n!))
      .ToDictionary(n => "ADR-" + n![..4], n => StatusLine(RepositoryRoot.Combine("docs", "adr", n!)));
    var rows = TableRows(RepositoryRoot.Combine("docs", "adr", "README.md"), "ADR", statusColumn: 2, digits: 4);

    AssertSameStatuses(files, rows, "docs/adr/README.md");
  }

  private static Dictionary<string, string> RequirementFiles() =>
    Directory.EnumerateFiles(Requirements("functional"), "REQ-*.md")
      .ToDictionary(f => Path.GetFileName(f)[..7], StatusLine);

  private static Dictionary<string, string[]> FeatureTags() =>
    Directory.EnumerateFiles(RepositoryRoot.Combine("tests", "Factory.Tests", "Acceptance", "Features"), "*.feature")
      .ToDictionary(f => f, f => RequirementTag().Matches(File.ReadAllText(f)).Select(m => m.Groups[1].Value).ToArray());

  private static string StatusLine(string file)
  {
    var match = StatusPattern().Match(File.ReadAllText(file));
    Assert.True(match.Success, $"{file} has no '- **Status:**' line");
    return match.Groups[1].Value.Trim();
  }

  /// <summary>Rows whose first cell is a link like <c>[REQ-001](…)</c>; status read from the given column.</summary>
  private static List<(string Id, string Status)> TableRows(string file, string prefix, int statusColumn, int digits = 3)
  {
    var first = new Regex($@"^\|\s*\[({prefix}-\d{{{digits}}})\]");
    return File.ReadLines(file)
      .Select(line => (line, match: first.Match(line)))
      .Where(x => x.match.Success)
      .Select(x => (x.match.Groups[1].Value, x.line.Split('|')[statusColumn + 1].Trim()))
      .ToList();
  }

  private static void AssertSameStatuses(IReadOnlyDictionary<string, string> defined, List<(string Id, string Status)> rows, string where)
  {
    var problems = new List<string>();
    foreach (var (id, status) in defined)
    {
      var matching = rows.Where(r => r.Id == id).ToList();
      if (matching.Count != 1)
      {
        problems.Add($"{id}: {matching.Count} rows in {where}, expected 1");
      }
      else if (matching[0].Status != status)
      {
        problems.Add($"{id}: status '{status}' but '{matching[0].Status}' in {where}");
      }
    }

    problems.AddRange(rows.Where(r => !defined.ContainsKey(r.Id)).Select(r => $"{r.Id}: row in {where} without a definition"));
    Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
  }

  [GeneratedRegex(@"^- \*\*Status:\*\*\s*(.+)$", RegexOptions.Multiline)]
  private static partial Regex StatusPattern();

  [GeneratedRegex(@"@(REQ-\d{3})\b")]
  private static partial Regex RequirementTag();

  [GeneratedRegex(@"^\d{4}-.+\.md$")]
  private static partial Regex AdrFileName();
}
