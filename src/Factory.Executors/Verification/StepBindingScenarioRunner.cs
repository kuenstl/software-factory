using System.Text;
using System.Xml.Linq;
using Factory.Core.Domain;
using Factory.Core.Verification;
using Factory.Executors.Copilot;

namespace Factory.Executors.Verification;

/// <summary>
/// Runs hidden scenarios by compiling them into an xUnit test class in the
/// checkout's test project (REQ-013 AC6): each step is matched against the
/// repository's <see cref="StepBindings"/>; a step without a binding fails its scenario.
/// </summary>
public sealed class StepBindingScenarioRunner(StepBindings bindings, TimeSpan timeout) : IScenarioRunner
{
  private const string ClassName = "FactoryHiddenScenarios";

  /// <summary>The demo bindings know nothing of generated steps; only the features count (ADR-0013).</summary>
  public Task<IReadOnlyList<ScenarioOutcome>> RunAsync(string checkout, AcceptanceSuite suite, CancellationToken ct = default) =>
    RunAsync(checkout, suite.Features, ct);

  public async Task<IReadOnlyList<ScenarioOutcome>> RunAsync(string checkout, IReadOnlyList<FeatureFile> scenarios, CancellationToken ct = default)
  {
    var parsed = scenarios.SelectMany(s => Parse(s)).ToList();
    if (parsed.Count == 0)
    {
      return [];
    }

    var project = Path.Combine(checkout, bindings.TestProject);
    await File.WriteAllTextAsync(Path.Combine(project, ClassName + ".cs"), Generate(parsed), ct);
    var results = Path.Combine(checkout, ".factory-hidden-results");
    var run = await ProcessRunner.RunAsync(
      checkout, "dotnet",
      ["test", bindings.TestProject, "--filter", $"FullyQualifiedName~{ClassName}", "--logger", "trx;LogFileName=hidden.trx", "--results-directory", results],
      timeout, ct);

    var trx = Path.Combine(results, "hidden.trx");
    if (!File.Exists(trx))
    {
      var reason = "the hidden scenarios did not build: " + LastLines(run.Output, 3);
      return parsed.Select(p => new ScenarioOutcome(p.Feature, p.Title, false, reason, Ran: false, Unbound: !AllBound(p))).ToList();
    }

    // A scenario with an unbound step fails without checking anything (REQ-027 AC4).
    var outcomes = ReadTrx(trx);
    return parsed.Select(p => outcomes.TryGetValue(p.DisplayName, out var o)
        ? new ScenarioOutcome(p.Feature, p.Title, o.Passed, o.Message, Ran: AllBound(p), Unbound: !AllBound(p))
        : new ScenarioOutcome(p.Feature, p.Title, false, "no result", Ran: false, Unbound: !AllBound(p))).ToList();
  }

  private bool AllBound(ParsedScenario scenario) => scenario.Steps.All(IsBound);

  private bool IsBound(string step) => bindings.Steps.Any(b => b.Pattern.IsMatch(step));

  private sealed record ParsedScenario(string Feature, string Title, IReadOnlyList<string> Steps, int Index)
  {
    public string DisplayName => $"{Feature} :: {Title} :: {Index}";
  }

  /// <summary>
  /// Reads the scenarios of a feature file: <c>Scenario</c>/<c>Example</c>, <c>Scenario Outline</c>/<c>Scenario Template</c>
  /// with <c>Examples</c> tables (one scenario per row), and <c>Background</c> steps (of the feature, or of the
  /// current <c>Rule</c>) put in front of each scenario.
  /// </summary>
  internal static IReadOnlyList<(string Title, IReadOnlyList<string> Steps)> ParseGherkin(string content)
  {
    var result = new List<(string, IReadOnlyList<string>)>();
    var featureBackground = new List<string>();
    var ruleBackground = new List<string>();
    var inRule = false;
    List<string>? target = null;
    string? title = null;
    var outline = false;
    var steps = new List<string>();
    List<string>? header = null;
    var rows = new List<List<(string Name, string Value)>>();

    void Flush()
    {
      if (title is not null)
      {
        var background = featureBackground.Concat(inRule ? ruleBackground : []).ToList();
        if (!outline)
        {
          result.Add((title, background.Concat(steps).ToList()));
        }
        else
        {
          foreach (var row in rows)
          {
            string Fill(string text) => row.Aggregate(text, (t, cell) => t.Replace($"<{cell.Name}>", cell.Value, StringComparison.Ordinal));
            result.Add(($"{Fill(title)} ({string.Join(", ", row.Select(c => c.Value))})", background.Concat(steps.Select(Fill)).ToList()));
          }
        }
      }

      title = null;
      outline = false;
      steps = [];
      header = null;
      rows = [];
      target = null;
    }

    foreach (var line in content.Replace("\r", "").Split('\n').Select(l => l.Trim()))
    {
      if (line.Length == 0 || line.StartsWith('#') || line.StartsWith('@'))
      {
        continue;
      }

      if (Keyword(line, "Rule:") is not null)
      {
        Flush();
        inRule = true;
        ruleBackground = [];
      }
      else if (Keyword(line, "Background:") is not null)
      {
        Flush();
        target = inRule ? ruleBackground : featureBackground;
      }
      else if ((Keyword(line, "Scenario Outline:") ?? Keyword(line, "Scenario Template:")) is { } outlineTitle)
      {
        Flush();
        (title, outline) = (outlineTitle, true);
        target = steps;
      }
      else if ((Keyword(line, "Scenario:") ?? Keyword(line, "Example:")) is { } scenarioTitle)
      {
        Flush();
        title = scenarioTitle;
        target = steps;
      }
      else if ((Keyword(line, "Examples:") ?? Keyword(line, "Scenarios:")) is not null)
      {
        target = null; // a new table follows; its first row is the header
        header = null;
      }
      else if (line.StartsWith('|') && outline)
      {
        var cells = line.Trim('|').Split('|').Select(c => c.Trim()).ToList();
        if (header is null)
        {
          header = cells;
        }
        else
        {
          rows.Add(header.Select((name, i) => (name, i < cells.Count ? cells[i] : "")).ToList());
        }
      }
      else if (target is not null && StepKeyword(line) is { } keyword)
      {
        target.Add(line[keyword.Length..].Trim());
      }
    }

    Flush();
    return result;
  }

  private static IEnumerable<ParsedScenario> Parse(FeatureFile scenario) =>
    ParseGherkin(scenario.Content).Select((s, i) => new ParsedScenario(scenario.FileName, s.Title, s.Steps, i + 1));

  private static string? Keyword(string line, string keyword) =>
    line.StartsWith(keyword, StringComparison.OrdinalIgnoreCase) ? line[keyword.Length..].Trim() : null;

  private static readonly string[] StepKeywords = ["Given ", "When ", "Then ", "And ", "But ", "* "];

  private static string? StepKeyword(string line) =>
    StepKeywords.FirstOrDefault(k => line.StartsWith(k, StringComparison.OrdinalIgnoreCase));

  private string Generate(IReadOnlyList<ParsedScenario> scenarios)
  {
    var code = new StringBuilder();
    code.AppendLine("// Generated by the Software Factory for verification only; never committed.");
    // Repositories often treat warnings as errors; unused setup variables must not fail the build.
    code.AppendLine("#pragma warning disable");
    foreach (var u in bindings.Usings.Prepend("Xunit").Prepend("System"))
    {
      code.Append("using ").Append(u).AppendLine(";");
    }

    code.AppendLine().Append("public class ").Append(ClassName).AppendLine().AppendLine("{");
    for (var i = 0; i < scenarios.Count; i++)
    {
      var s = scenarios[i];
      code.Append("  [Fact(DisplayName = ").Append(Literal(s.DisplayName)).AppendLine(")]");
      code.Append("  public void Scenario_").Append(i + 1).AppendLine("()").AppendLine("  {");
      code.Append("    ").AppendLine(bindings.Setup);
      foreach (var step in s.Steps)
      {
        var binding = bindings.Steps.Select(b => (b, m: b.Pattern.Match(step))).FirstOrDefault(x => x.m.Success);
        code.Append("    ").AppendLine(binding.b is null
          ? $"Assert.Fail({Literal("No binding for the step: " + step)});"
          : binding.b.Code(binding.m));
      }

      code.AppendLine("  }").AppendLine();
    }

    return code.AppendLine("}").ToString();
  }

  private static Dictionary<string, (bool Passed, string Message)> ReadTrx(string path)
  {
    var doc = XDocument.Load(path);
    XNamespace ns = doc.Root!.Name.Namespace;
    return doc.Descendants(ns + "UnitTestResult")
      .GroupBy(r => (string?)r.Attribute("testName") ?? "")
      .ToDictionary(
        g => g.Key,
        g =>
        {
          var r = g.First();
          var passed = (string?)r.Attribute("outcome") == "Passed";
          var message = r.Descendants(ns + "Message").FirstOrDefault()?.Value.Trim() ?? (passed ? "passed" : "failed");
          return (passed, message.Split('\n')[0].Trim());
        });
  }

  private static string Literal(string text) => "\"" + text.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";

  private static string LastLines(string text, int count) =>
    string.Join(" ", text.Replace("\r", "").Split('\n').Where(l => l.Trim().Length > 0).TakeLast(count).Select(l => l.Trim()));
}
