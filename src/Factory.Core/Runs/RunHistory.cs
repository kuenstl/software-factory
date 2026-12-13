using Factory.Core.Domain;

namespace Factory.Core.Runs;

/// <summary>
/// The <c>{{runHistory}}</c> of a factory retrospective (REQ-029): one line per finished run, newest
/// first, with what the factory knows about how it went. Pure. The lines hold ticket-derived text
/// (open questions, findings), so the prompt delimits them as untrusted data.
/// </summary>
public static class RunHistory
{
  /// <summary>How many runs a retrospective reads.</summary>
  public const int MaxRuns = 30;

  /// <summary>The text of the placeholder; "(no finished runs yet)" when there are none.</summary>
  /// <param name="runs">Runs with their results; unfinished runs and the retrospective itself are left out by the caller.</param>
  public static string Describe(IEnumerable<Run> runs)
  {
    var lines = runs
      .Where(r => r.Result is not null)
      .OrderByDescending(r => r.Id)
      .Take(MaxRuns)
      .Select(Line)
      .ToList();
    return lines.Count == 0 ? "(no finished runs yet)" : string.Join('\n', lines);
  }

  /// <summary>One run, e.g. <c>- run 7 ACME-101 implement-ticket v1: failed (prompt); scenarios 1 of 3; …</c>.</summary>
  public static string Line(Run run)
  {
    var result = run.Result!;
    var parts = new List<string>
    {
      $"- run {run.Id} {run.TicketKey} {run.RunType} {run.PromptVersion}: {run.Status.ToString().ToLowerInvariant()}"
        + (result.FailureCategory is { } c ? $" ({FailureCategories.Name(c)})" : ""),
    };
    if (result.ScenariosTotal is > 0)
    {
      parts.Add($"scenarios {result.ScenariosPassed ?? 0} of {result.ScenariosTotal}");
    }

    if (result.MutantsCounted is > 0)
    {
      parts.Add($"mutants killed {result.MutantsKilled ?? 0} of {result.MutantsCounted}");
    }

    if (result.MutationFlag is { } flag)
    {
      parts.Add($"flag: {flag}");
    }

    parts.AddRange(result.GuardFindings.Select(f => $"guard: {f}"));
    parts.AddRange(result.OpenQuestions.Select(q => $"question: {q}"));
    return string.Join("; ", parts.Select(OneLine));
  }

  // A run is one line: newlines inside a finding would make it look like the next run.
  private static string OneLine(string text) => string.Join(' ', text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)).Trim();
}
