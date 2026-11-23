using System.Text.RegularExpressions;

namespace Factory.Core.Configuration;

/// <summary>
/// Checks and renders the run prompt templates in <c>factory/prompts/</c>
/// (REQ-010 AC3, AC5). Placeholders look like <c>{{ticket.key}}</c>; nothing
/// else is special.
/// </summary>
public static partial class PromptTemplate
{
  /// <summary>The sections every template must have, in any order.</summary>
  public static readonly IReadOnlyList<string> RequiredSections = ["## Goal", "## Constraints", "## Definition of done", "## When blocked"];

  /// <summary>Placeholders whose values come from tickets, specs or repositories and are delimited as untrusted data.</summary>
  public static readonly IReadOnlySet<string> UntrustedPlaceholders = new HashSet<string> { "ticket.summary", "spec", "impactFiles" };

  /// <summary>Placeholders whose values come from the configuration or are validated (ticket keys).</summary>
  public static readonly IReadOnlySet<string> TrustedPlaceholders = new HashSet<string> { "ticket.key", "definitionOfDone", "testCommand", "runType", "promptVersion" };

  /// <summary>Placeholders only the task loop's implementer template knows (REQ-017); they come from model output, so they are untrusted.</summary>
  public static readonly IReadOnlySet<string> TaskUntrustedPlaceholders = new HashSet<string> { "task.title", "task.brief", "findings" };

  /// <summary>Placeholders only the task loop's implementer template knows, set by the orchestrator.</summary>
  public static readonly IReadOnlySet<string> TaskTrustedPlaceholders = new HashSet<string> { "task.number", "task.count", "round", "maxFixRounds" };

  /// <summary>Every problem of one template's text.</summary>
  /// <param name="taskTemplate"><c>true</c> for <c>task-loop/implementer.md</c>, which may also use the task placeholders.</param>
  public static IReadOnlyList<string> Check(string template, bool taskTemplate = false)
  {
    var problems = new List<string>();
    var lines = template.Split('\n').Select(l => l.TrimEnd('\r').TrimEnd()).ToHashSet(StringComparer.OrdinalIgnoreCase);
    problems.AddRange(RequiredSections.Where(s => !lines.Contains(s)).Select(s => $"missing section \"{s}\""));
    problems.AddRange(PlaceholdersIn(template)
      .Where(p => !UntrustedPlaceholders.Contains(p) && !TrustedPlaceholders.Contains(p)
        && !(taskTemplate && (TaskUntrustedPlaceholders.Contains(p) || TaskTrustedPlaceholders.Contains(p))))
      .Distinct()
      .Select(p => $"unknown placeholder {{{{{p}}}}}"));
    return problems;
  }

  /// <summary>Replaces every placeholder; untrusted values are wrapped with <see cref="UntrustedData"/>.</summary>
  /// <exception cref="ArgumentException">The template uses a placeholder without a value.</exception>
  public static string Render(string template, IReadOnlyDictionary<string, string> values) =>
    Placeholder().Replace(template, match =>
    {
      var name = match.Groups[1].Value;
      if (!values.TryGetValue(name, out var value))
      {
        throw new ArgumentException($"No value for placeholder {{{{{name}}}}}");
      }

      return UntrustedPlaceholders.Contains(name) || TaskUntrustedPlaceholders.Contains(name) ? UntrustedData.Wrap(name, value) : value;
    });

  private static IEnumerable<string> PlaceholdersIn(string template) =>
    Placeholder().Matches(template).Select(m => m.Groups[1].Value);

  [GeneratedRegex(@"\{\{\s*([A-Za-z][A-Za-z0-9.]*)\s*\}\}")]
  private static partial Regex Placeholder();
}
