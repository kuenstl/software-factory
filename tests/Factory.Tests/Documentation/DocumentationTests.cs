using System.Text.RegularExpressions;
using Factory.Tests.Support;

namespace Factory.Tests.Documentation;

/// <summary>
/// QUAL-008: requirement and ADR files carry what their generated indexes need (number, title,
/// status, date, traceability), Gherkin tags name real requirements, the quality traceability
/// table agrees, and no number is used twice. The indexes themselves are generated into
/// docs/generated/ and not committed (ADR-0071). Ported from agent-pipeline's
/// scripts/check-requirements-traceability.sh and check-adr-index.sh.
/// </summary>
public partial class DocumentationTests
{
  private static readonly string[] Lifecycle = ["Proposed", "Accepted", "Implemented", "Obsolete"];

  private static string Requirements(params string[] parts) => RepositoryRoot.Combine(["docs", "requirements", .. parts]);

  [Fact]
  public void RequirementFiles_WhenIndexed_ShouldHaveAHeadingWithTheirOwnNumberAndAMilestone()
  {
    var problems = RequirementPaths()
      .Select(f => (File: Path.GetFileName(f), Text: File.ReadAllText(f)))
      .Where(f => RequirementHeading().Match(f.Text) is not { Success: true } m || m.Groups[1].Value != f.File[..7] || !Field(f.Text, "Milestone"))
      .Select(f => f.File);

    Assert.Empty(problems);
  }

  [Fact]
  public void RequirementFiles_WhenTraced_ShouldHaveGherkinTestsAndImplementationFields()
  {
    var untraced = RequirementPaths()
      .Select(f => (File: Path.GetFileName(f), Text: File.ReadAllText(f)))
      .Where(f => !Field(f.Text, "Gherkin") || !Field(f.Text, "Tests") || !Field(f.Text, "Implementation"))
      .Select(f => f.File);

    Assert.Empty(untraced);
  }

  [Fact]
  public void FunctionalRequirements_WhenTraced_ShouldNotBeCommittedAsATable()
  {
    // The functional tables are generated into docs/generated/ (ADR-0071): a committed copy
    // would go stale and conflict between branches again.
    var committed = new[] { Requirements("functional-requirements.md"), Requirements("traceability.md") }
      .Where(f => TableRows(f, "REQ", statusColumn: 1).Count > 0 || File.ReadAllText(f).Contains("BEGIN generated", StringComparison.Ordinal));

    Assert.Empty(committed);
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
  public void AdrFiles_WhenIndexed_ShouldHaveAHeadingWithTheirOwnNumberAndAStatus()
  {
    var problems = AdrFiles()
      .Where(f => AdrHeading().Match(File.ReadAllText(f.Value)) is not { Success: true } m || "ADR-" + m.Groups[1].Value != f.Key || StatusLine(f.Value).Length == 0)
      .Select(f => f.Key);

    Assert.Empty(problems);
  }

  [Fact]
  public void AdrFiles_WhenLogged_ShouldHaveAnIsoDate()
  {
    var undated = AdrFiles().Where(f => !IsoDate().IsMatch(DateLine(f.Value))).Select(f => f.Key);

    Assert.Empty(undated);
  }

  [Fact]
  public void AdrStatuses_WhenTheyNameAnotherAdr_ShouldNameAnExistingOne()
  {
    var known = AdrFiles().Keys.ToHashSet();

    var dangling = AdrFiles()
      .SelectMany(f => AdrReference().Matches(StatusLine(f.Value)).Select(m => (f.Key, Named: m.Value)))
      .Where(r => !known.Contains(r.Named))
      .Select(r => $"{r.Key} names {r.Named}");

    Assert.Empty(dangling);
  }

  [Fact]
  public void AdrIndexes_WhenGenerated_ShouldNotBeCommitted()
  {
    // The ADR index and the arc42 §9 log are generated into docs/generated/ (ADR-0071).
    var committed = new[] { RepositoryRoot.Combine("docs", "adr", "README.md"), Arc42("09-architecture-decisions.md"), RepositoryRoot.Combine("docs", "api-notes.md") }
      .Where(f => TableRows(f, "ADR", statusColumn: 1, digits: 4).Count > 0 || File.ReadAllText(f).Contains("BEGIN generated", StringComparison.Ordinal));

    Assert.Empty(committed);
    Assert.Contains("docs/generated/", File.ReadAllLines(RepositoryRoot.Combine(".gitignore")));
  }

  [Fact]
  public void AdrFiles_WhenNumbered_ShouldUseEachNumberOnce()
  {
    var files = Directory.EnumerateFiles(RepositoryRoot.Combine("docs", "adr"), "*.md")
      .Select(Path.GetFileName).Where(n => AdrFileName().IsMatch(n!));

    AssertUniqueNumbers(files!, length: 4, "docs/adr");
  }

  [Fact]
  public void RequirementFiles_WhenNumbered_ShouldUseEachNumberOnce()
  {
    var files = Directory.EnumerateFiles(Requirements("functional"), "REQ-*.md").Select(Path.GetFileName);

    AssertUniqueNumbers(files!, length: 7, "docs/requirements/functional");
  }

  [Fact]
  public void Arc42_WhenDocumented_ShouldHaveAllTwelveSections()
  {
    var present = Directory.EnumerateFiles(Arc42(), "*.md").Select(Path.GetFileName).ToHashSet();

    var missing = Arc42Sections.Where(s => !present.Contains(s));

    Assert.Empty(missing);
  }

  private static readonly string[] Arc42Sections =
  [
    "01-introduction-and-goals.md", "02-architecture-constraints.md", "03-context-and-scope.md",
    "04-solution-strategy.md", "05-building-block-view.md", "06-runtime-view.md",
    "07-deployment-view.md", "08-crosscutting-concepts.md", "09-architecture-decisions.md",
    "10-quality-requirements.md", "11-risks-and-technical-debt.md", "12-glossary.md",
  ];

  private static string Arc42(params string[] parts) => RepositoryRoot.Combine(["docs", "architecture", "arc42", .. parts]);

  private static Dictionary<string, string> AdrFiles() =>
    Directory.EnumerateFiles(RepositoryRoot.Combine("docs", "adr"), "*.md")
      .Where(f => AdrFileName().IsMatch(Path.GetFileName(f)))
      .GroupBy(f => "ADR-" + Path.GetFileName(f)[..4])
      .ToDictionary(g => g.Key, g => g.First());

  private static string DateLine(string file)
  {
    var match = DatePattern().Match(File.ReadAllText(file));
    Assert.True(match.Success, $"{file} has no '- **Date:**' line");
    return match.Groups[1].Value.Trim();
  }

  private static Dictionary<string, string> RequirementFiles() =>
    RequirementPaths()
      .GroupBy(f => Path.GetFileName(f)[..7])
      .ToDictionary(g => g.Key, g => StatusLine(g.First()));

  private static IEnumerable<string> RequirementPaths() => Directory.EnumerateFiles(Requirements("functional"), "REQ-*.md");

  private static bool Field(string text, string name) =>
    Regex.IsMatch(text, $@"^- \*\*{name}:\*\*[ \t]*\S", RegexOptions.Multiline);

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

  /// <summary>Two branches can each take the next number; the later one runs <c>docs.mjs renumber</c> (ADR-0061, ADR-0071).</summary>
  private static void AssertUniqueNumbers(IEnumerable<string> fileNames, int length, string where)
  {
    var twice = fileNames.GroupBy(n => n[..length]).Where(g => g.Count() > 1)
      .Select(g => $"{g.Key} in {where}: {string.Join(", ", g)}");

    Assert.True(!twice.Any(), "Number used twice; run node tools/docs/docs.mjs renumber: " + string.Join("; ", twice));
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

  [GeneratedRegex(@"^- \*\*Date:\*\*\s*(.+)$", RegexOptions.Multiline)]
  private static partial Regex DatePattern();

  [GeneratedRegex(@"@(REQ-\d{3})\b")]
  private static partial Regex RequirementTag();

  [GeneratedRegex(@"^\d{4}-.+\.md$")]
  private static partial Regex AdrFileName();

  [GeneratedRegex(@"^# ADR-(\d{4}): \S", RegexOptions.Multiline)]
  private static partial Regex AdrHeading();

  [GeneratedRegex(@"^## (REQ-\d{3}): \S", RegexOptions.Multiline)]
  private static partial Regex RequirementHeading();

  [GeneratedRegex(@"^\d{4}-\d{2}-\d{2}$")]
  private static partial Regex IsoDate();

  [GeneratedRegex(@"ADR-\d{4}")]
  private static partial Regex AdrReference();
}
