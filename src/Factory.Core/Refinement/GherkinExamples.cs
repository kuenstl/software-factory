using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Factory.Core.Refinement;

/// <summary>A Gherkin step parsed from an example sentence.</summary>
public sealed record GherkinStep(string Keyword, string Text);

/// <summary>
/// Turns refinement examples into Gherkin (REQ-002 AC8, AC9). Ported from
/// agent-pipeline's <c>src/lib/domain/gherkin.ts</c>.
/// </summary>
public static partial class GherkinExamples
{
  public const string ExampleHint =
      "An example needs a Given, then a When, then a Then, e.g. \"Given a target of 20 °C, when it is 23:00, then the effective target is 17 °C\".";

  /// <summary>
  /// Parses "Given …, when …, then …" into steps. Returns <c>null</c> unless the
  /// sentence starts with Given and has a When after it and a Then after the When;
  /// further "and"/"but" clauses become And steps.
  /// </summary>
  public static IReadOnlyList<GherkinStep>? ParseExample(string sentence)
  {
    var parts = Keyword().Split(sentence.Trim().TrimEnd('.', ';'));
    if (parts[0].Trim(' ', ',', '\t') != "")
    {
      return null;
    }

    var steps = new List<GherkinStep>();
    var phase = "start";
    for (var i = 1; i < parts.Length; i += 2)
    {
      var word = parts[i].ToLowerInvariant();
      var text = (i + 1 < parts.Length ? parts[i + 1] : "").Trim(' ', ',', '\t');
      if (text.Length == 0)
      {
        return null;
      }

      switch (word)
      {
        case "given" when phase == "start":
          phase = "given";
          steps.Add(new GherkinStep("Given", text));
          break;
        case "when" when phase == "given":
          phase = "when";
          steps.Add(new GherkinStep("When", text));
          break;
        case "then" when phase == "when":
          phase = "then";
          steps.Add(new GherkinStep("Then", text));
          break;
        case "and" or "but" when phase != "start":
          steps.Add(new GherkinStep("And", text));
          break;
        default:
          return null;
      }
    }

    return phase == "then" ? steps : null;
  }

  /// <summary>Lower case without accents; runs of other characters become one hyphen; cut at a word boundary.</summary>
  public static string Slugify(string text, int max = 40)
  {
    // ß has no decomposition; German rule names are common in this team.
    var decomposed = text.ToLowerInvariant().Replace("ß", "ss").Normalize(NormalizationForm.FormD);
    var plain = new StringBuilder();
    foreach (var c in decomposed.Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark))
    {
      plain.Append(c);
    }

    var full = NonSlug().Replace(plain.ToString(), "-").Trim('-');
    if (full.Length <= max)
    {
      return full;
    }

    var cut = full[..(max + 1)];
    var lastBreak = cut.LastIndexOf('-');
    return lastBreak > 0 ? cut[..lastBreak] : full[..max];
  }

  /// <summary><c>&lt;key&gt;-&lt;rule slug&gt;.feature</c>, unique within the ticket.</summary>
  public static IReadOnlyList<string> FeatureFileNames(string ticketKey, IReadOnlyList<string> ruleNames)
  {
    var used = new HashSet<string>(StringComparer.Ordinal);
    var names = new List<string>();
    for (var i = 0; i < ruleNames.Count; i++)
    {
      var slug = Slugify(ruleNames[i]);
      var stem = $"{ticketKey.ToLowerInvariant()}-{(slug.Length > 0 ? slug : $"rule-{i + 1}")}";
      var name = $"{stem}.feature";
      for (var n = 2; !used.Add(name); n++)
      {
        name = $"{stem}-{n}.feature";
      }

      names.Add(name);
    }

    return names;
  }

  /// <summary>
  /// One feature file for one rule: a scenario per example, titled by its Given. A rule's EARS
  /// sentence (REQ-038) comes first in the description, after a label, so no line of the
  /// description starts with a step keyword.
  /// </summary>
  public static string Feature(string ticketKey, string summary, string why, string ruleName, IReadOnlyList<string> examples, string requirement = "")
  {
    var text = new StringBuilder();
    text.Append('@').Append(ticketKey).Append('\n');
    text.Append("Feature: ").Append(summary.Trim()).Append(" — ").Append(ruleName.Trim()).Append("\n\n");
    if (EarsRequirement.Parse(requirement) is { } rule)
    {
      text.Append("  EARS (").Append(EarsRequirement.Label(rule.Pattern)).Append("): ").Append(rule.Sentence.ReplaceLineEndings(" ")).Append('\n');
    }

    if (why.Trim().Length > 0)
    {
      text.Append("  ").Append(why.Trim().ReplaceLineEndings(" ")).Append('\n');
    }

    if (text[^2] != '\n')
    {
      text.Append('\n');
    }

    var titles = new Dictionary<string, int>(StringComparer.Ordinal);
    foreach (var example in examples)
    {
      var steps = ParseExample(example) ?? [];
      var title = steps.Count > 0 ? char.ToUpperInvariant(steps[0].Text[0]) + steps[0].Text[1..] : "Example";
      var seen = titles[title] = titles.GetValueOrDefault(title) + 1;
      text.Append("  Scenario: ").Append(seen > 1 ? $"{title} ({seen})" : title).Append('\n');
      foreach (var step in steps)
      {
        text.Append("    ").Append(step.Keyword).Append(' ').Append(step.Text).Append('\n');
      }

      text.Append('\n');
    }

    return text.ToString().TrimEnd('\n') + "\n";
  }

  [GeneratedRegex(@"\b(given|when|then|and|but)\b", RegexOptions.IgnoreCase)]
  private static partial Regex Keyword();

  [GeneratedRegex("[^a-z0-9]+")]
  private static partial Regex NonSlug();
}
