using System.Text.RegularExpressions;
using System.Xml.Linq;
using Factory.Core.Domain;
using Factory.Core.Verification;
using Factory.Executors.Copilot;

namespace Factory.Executors.Verification;

/// <summary>Where a repository keeps its Reqnroll step definitions (ADR-0085).</summary>
/// <param name="Project">Repository-relative folder of the test project that references <c>Reqnroll.xUnit</c>.</param>
/// <param name="Steps">Repository-relative folder of its <c>[Binding]</c> classes; taken from the base commit.</param>
public sealed record ReqnrollScenarios(string Project, string Steps);

/// <summary>
/// Runs hidden scenarios through the repository's own Reqnroll step definitions (REQ-013 AC5, AC8,
/// ADR-0085): each feature goes, tagged <c>@factory-hidden</c>, into its own folder of the test project,
/// and <c>dotnet test</c> runs only that tag. The step definitions are those of the checkout's
/// <c>HEAD</c>, the base commit: the patch does not grade itself.
/// </summary>
public sealed partial class ReqnrollScenarioRunner(ReqnrollScenarios repository, TimeSpan timeout) : IScenarioRunner
{
  /// <summary>The tag every hidden feature gets; the test filter's category.</summary>
  public const string Tag = "factory-hidden";

  private const string Folder = "FactoryHidden";

  /// <summary>How the message of a scenario with a step without a step definition starts; the step follows.</summary>
  public const string NoBinding = "No binding for the step: ";

  /// <summary>Where the repository keeps its step definitions.</summary>
  public ReqnrollScenarios Repository => repository;

  /// <summary>Runs hidden features through the repository's step definitions alone.</summary>
  public Task<IReadOnlyList<ScenarioOutcome>> RunAsync(string checkout, IReadOnlyList<FeatureFile> scenarios, CancellationToken ct = default) =>
    RunAsync(checkout, AcceptanceSuite.Of(scenarios), ct);

  /// <summary>
  /// Runs the suite: in its own project (the factory's, REQ-qj87) or the configured one, with the step folder put back to
  /// <c>HEAD</c> and then the suite's generated files written over the checkout (ADR-phw6).
  /// </summary>
  public async Task<IReadOnlyList<ScenarioOutcome>> RunAsync(string checkout, AcceptanceSuite suite, CancellationToken ct = default)
  {
    var features = suite.Features.Select((f, i) => new HiddenFeature(f, $"F{i + 1:000}", StepBindingScenarioRunner.ParseGherkin(f.Content))).ToList();
    if (features.All(f => f.Scenarios.Count == 0))
    {
      return [];
    }

    var projectFolder = suite.Project ?? repository.Project;
    await RestoreStepsAsync(checkout, suite.Steps ?? (suite.Project is null ? repository.Steps : $"{suite.Project}/Steps"), ct);
    await AcceptanceSuiteWriter.WriteAsync(checkout, suite.Files, ct);
    var project = Path.Combine(checkout, projectFolder);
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
      ["test", projectFolder, "--filter", $"Category={Tag}", "--logger", "trx;LogFileName=hidden.trx", "--results-directory", results],
      timeout, ct);

    var trx = Path.Combine(results, "hidden.trx");
    if (!File.Exists(trx))
    {
      // Without a build Reqnroll cannot tell which steps are defined: nothing ran, nothing is known unbound. A build that
      // failed only for want of the code seam fails today, as new behaviour does (REQ-qj87 AC6).
      var seam = AcceptanceSuiteWriter.OnlySeamMissing(run.Output, suite.SeamMembers ?? [], suite.SeamTypes);
      var errors = AcceptanceSuiteWriter.CompilerErrors(run.Output);
      var reason = seam
        ? SeamReason(run.Output, suite)
        : ScenarioOutcome.DidNotBuild + (errors.Length > 0 ? errors : LastLines(run.Output, 3));
      if (!seam)
      {
        return features.SelectMany(f => f.Scenarios.Select(s => new ScenarioOutcome(f.File.FileName, s.Title, false, reason, Ran: false))).ToList();
      }

      // REQ-qj87 AC17: once the seam exists the scenarios build, and a step without a definition would only show then.
      // Its scenario is unbound now, read from the step definitions' expressions.
      var patterns = StepDefinitionScan.Read(project);
      return features.SelectMany(f => f.Scenarios.Select(s =>
        s.Steps.FirstOrDefault(step => !StepDefinitionScan.IsBound(patterns, step)) is { } unbound
          ? new ScenarioOutcome(f.File.FileName, s.Title, false, NoBinding + unbound, Ran: false, Unbound: true, NeedsSeam: true)
          : new ScenarioOutcome(f.File.FileName, s.Title, false, reason, Ran: false, NeedsSeam: true))).ToList();
    }

    return Outcomes(trx, features);
  }

  /// <summary>
  /// Why the scenarios need the seam (REQ-qj87 AC22): the members and types the compiler's errors name, else the whole
  /// seam, then at most three of those errors.
  /// </summary>
  internal static string SeamReason(string buildOutput, AcceptanceSuite suite)
  {
    var members = suite.SeamMembers ?? [];
    var missing = AcceptanceSuiteWriter.MissingSeam(buildOutput, members, suite.SeamTypes);
    var named = missing.Count > 0 ? missing : members.Count > 0 ? members : suite.SeamTypes ?? [];
    var errors = AcceptanceSuiteWriter.CompilerErrors(buildOutput, 3).Split('\n', StringSplitOptions.RemoveEmptyEntries);
    return ScenarioOutcome.NeedsTheSeam + string.Join(", ", named) + string.Concat(errors.Select(e => "; " + e));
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
  private static async Task RestoreStepsAsync(string checkout, string stepsFolder, CancellationToken ct)
  {
    var steps = Path.Combine(checkout, stepsFolder);
    if (Directory.Exists(steps))
    {
      Directory.Delete(steps, recursive: true);
    }

    var tracked = await ProcessRunner.GitAsync(checkout, ct, "ls-tree", "--name-only", "HEAD", "--", stepsFolder.Replace('\\', '/').TrimEnd('/'));
    if (tracked.Trim().Length > 0)
    {
      await ProcessRunner.GitAsync(checkout, ct, "checkout", "--quiet", "HEAD", "--", stepsFolder);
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
      return new ScenarioOutcome(feature, title, false, step is null ? "No binding for the step" : NoBinding + step, Ran: false, Unbound: true);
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
