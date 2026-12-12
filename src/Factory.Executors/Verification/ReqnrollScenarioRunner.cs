using System.Text.RegularExpressions;
using System.Xml.Linq;
using Factory.Core.Domain;
using Factory.Core.Verification;
using Factory.Executors.Copilot;

namespace Factory.Executors.Verification;

/// <summary>Where a repository keeps its Reqnroll step definitions (ADR-0083).</summary>
/// <param name="Project">Repository-relative folder of the test project that references <c>Reqnroll.xUnit</c>.</param>
/// <param name="Steps">Repository-relative folder of its <c>[Binding]</c> classes; taken from the base commit.</param>
public sealed record ReqnrollScenarios(string Project, string Steps);

/// <summary>
/// Runs hidden scenarios through the repository's own Reqnroll step definitions (REQ-013 AC5, AC8,
/// ADR-0083): each feature goes, tagged <c>@factory-hidden</c>, into its own folder of the test project,
/// and <c>dotnet test</c> runs only that tag. The step definitions are those of the checkout's
/// <c>HEAD</c>, the base commit: the patch does not grade itself.
/// </summary>
public sealed partial class ReqnrollScenarioRunner(ReqnrollScenarios repository, TimeSpan timeout) : IScenarioRunner
{
  /// <summary>The tag every hidden feature gets; the test filter's category.</summary>
  public const string Tag = "factory-hidden";

  private const string Folder = "FactoryHidden";

  /// <summary>Where the repository keeps its step definitions.</summary>
  public ReqnrollScenarios Repository => repository;

  public async Task<IReadOnlyList<ScenarioOutcome>> RunAsync(string checkout, IReadOnlyList<FeatureFile> scenarios, CancellationToken ct = default)
  {
    var features = scenarios.Select((f, i) => new HiddenFeature(f, $"F{i + 1:000}", StepBindingScenarioRunner.ParseGherkin(f.Content))).ToList();
    if (features.All(f => f.Scenarios.Count == 0))
    {
      return [];
    }

    await RestoreStepsAsync(checkout, ct);
    var project = Path.Combine(checkout, repository.Project);
    var hidden = Path.Combine(project, Folder);
    if (Directory.Exists(hidden))
    {
      Directory.Delete(hidden, recursive: true);
    }

    foreach (var feature in features)
    {
      var folder = Directory.CreateDirectory(Path.Combine(hidden, feature.Folder)).FullName;
      await File.WriteAllTextAsync(Path.Combine(folder, Path.GetFileName(feature.File.FileName)), $"@{Tag}\n{feature.File.Content}", ct);
    }

    var results = Path.Combine(checkout, ".factory-hidden-results");
    var run = await ProcessRunner.RunAsync(
      checkout, "dotnet",
      ["test", repository.Project, "--filter", $"Category={Tag}", "--logger", "trx;LogFileName=hidden.trx", "--results-directory", results],
      timeout, ct);

    var trx = Path.Combine(results, "hidden.trx");
    if (!File.Exists(trx))
    {
      // Without a build Reqnroll cannot tell which steps are defined: nothing ran, nothing is known unbound.
      var reason = "the hidden scenarios did not build: " + LastLines(run.Output, 3);
      return features.SelectMany(f => f.Scenarios.Select(s => new ScenarioOutcome(f.File.FileName, s.Title, false, reason, Ran: false))).ToList();
    }

    return Outcomes(trx, features);
  }

  /// <summary>A hidden feature and the folder of the test project it is written to.</summary>
  internal sealed record HiddenFeature(FeatureFile File, string Folder, IReadOnlyList<(string Title, IReadOnlyList<string> Steps)> Scenarios);

  /// <summary>Each scenario's outcome from the TRX file of the run; a scenario without a result did not run.</summary>
  internal static IReadOnlyList<ScenarioOutcome> Outcomes(string trx, IReadOnlyList<HiddenFeature> features)
  {
    var tests = ReadTrx(trx);
    return features.SelectMany(f => f.Scenarios.Select((s, i) => Outcome(f.File.FileName, s.Title, Find(tests, f.Folder, s.Title, i)))).ToList();
  }

  /// <summary>Puts the step definitions back as they are at <c>HEAD</c>; what the patch added there goes.</summary>
  private async Task RestoreStepsAsync(string checkout, CancellationToken ct)
  {
    var steps = Path.Combine(checkout, repository.Steps);
    if (Directory.Exists(steps))
    {
      Directory.Delete(steps, recursive: true);
    }

    var tracked = await ProcessRunner.GitAsync(checkout, ct, "ls-tree", "--name-only", "HEAD", "--", repository.Steps.Replace('\\', '/').TrimEnd('/'));
    if (tracked.Trim().Length > 0)
    {
      await ProcessRunner.GitAsync(checkout, ct, "checkout", "--quiet", "HEAD", "--", repository.Steps);
    }
  }

  private static ScenarioOutcome Outcome(string feature, string title, TrxResult? result)
  {
    if (result is null)
    {
      return new ScenarioOutcome(feature, title, false, "no result", Ran: false);
    }

    // Reqnroll reports a step without a step definition as pending: "No matching step definition found".
    if (result.Message.Contains("No matching step definition found", StringComparison.Ordinal))
    {
      var step = UndefinedStep(result.Output);
      return new ScenarioOutcome(feature, title, false, "No binding for the step" + (step is null ? "" : ": " + step), Ran: false, Unbound: true);
    }

    return new ScenarioOutcome(feature, title, result.Passed, result.Passed ? "passed" : FirstLine(result.Message));
  }

  /// <summary>
  /// A scenario's result: by the generated class's namespace, which ends in the feature's folder, and by its
  /// title, or for an outline row by <c>__pickleIndex</c>, the scenario's place in the feature
  /// (<c>docs/api-notes/reqnroll.md</c>).
  /// </summary>
  private static TrxResult? Find(IReadOnlyList<TrxResult> tests, string folder, string title, int index)
  {
    var inFolder = tests.Where(t => t.ClassName.Contains($".{Folder}.{folder}.", StringComparison.Ordinal)).ToList();
    return inFolder.FirstOrDefault(t => t.Name.Contains($"__pickleIndex: \"{index}\"", StringComparison.Ordinal))
      ?? inFolder.FirstOrDefault(t => t.Name == title);
  }

  private sealed record TrxResult(string ClassName, string Name, bool Passed, string Message, string Output);

  private static List<TrxResult> ReadTrx(string path)
  {
    var doc = XDocument.Load(path);
    XNamespace ns = doc.Root!.Name.Namespace;
    var classes = doc.Descendants(ns + "UnitTest").ToDictionary(
      t => (string?)t.Attribute("id") ?? "",
      t => (string?)t.Element(ns + "TestMethod")?.Attribute("className") ?? "");
    return doc.Descendants(ns + "UnitTestResult").Select(r => new TrxResult(
      classes.GetValueOrDefault((string?)r.Attribute("testId") ?? "", ""),
      (string?)r.Attribute("testName") ?? "",
      (string?)r.Attribute("outcome") == "Passed",
      r.Descendants(ns + "Message").FirstOrDefault()?.Value.Trim() ?? "",
      r.Descendants(ns + "StdOut").FirstOrDefault()?.Value ?? "")).ToList();
  }

  // Reqnroll's trace: the step's line, then "-> undefined: …". The keyword goes, as in the step bindings' message.
  private static string? UndefinedStep(string output)
  {
    var lines = output.Replace("\r", "").Split('\n');
    var at = Array.FindIndex(lines, l => l.TrimStart().StartsWith("-> undefined", StringComparison.Ordinal));
    return at > 0 ? Keyword().Replace(lines[at - 1].Trim(), "") : null;
  }

  [GeneratedRegex(@"^(Given|When|Then|And|But|\*)\s+")]
  private static partial Regex Keyword();

  private static string FirstLine(string text) => text.Split('\n')[0].Trim() is { Length: > 0 } line ? line : "failed";

  private static string LastLines(string text, int count) =>
    string.Join(" ", text.Replace("\r", "").Split('\n').Where(l => l.Trim().Length > 0).TakeLast(count).Select(l => l.Trim()));
}
