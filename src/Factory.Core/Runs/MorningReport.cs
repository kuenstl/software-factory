using System.Text.RegularExpressions;
using Factory.Core.Domain;

namespace Factory.Core.Runs;

/// <summary>A run of a night, ready for the report.</summary>
public sealed record ReportRow(Run Run, RunResult? Result, FailureCategory? Category);

/// <summary>Two or more prompt versions of one ticket, side by side (REQ-006 AC3, AC6).</summary>
/// <param name="Better">The run with the higher scenario score, then fewer tokens; <c>null</c> when no run could be scored.</param>
public sealed record Experiment(string Group, string TicketKey, IReadOnlyList<ReportRow> Runs, ReportRow? Better);

/// <summary>An open question turned into a suggested improvement (REQ-006 AC4, AC7).</summary>
public sealed record Suggestion(string TicketKey, int RunId, string Question, string Target);

/// <summary>An item a report-level run found, e.g. tech debt: a candidate for a new ticket (REQ-025 AC4).</summary>
public sealed record Finding(string TicketKey, int RunId, string RunType, string Text);

public sealed record MorningReportData(DateOnly Night, IReadOnlyList<ReportRow> Rows, IReadOnlyList<Experiment> Experiments, IReadOnlyList<Suggestion> Suggestions, IReadOnlyList<Finding>? Findings = null)
{
  /// <summary>What report-level runs found; their items are not suggestions for the prompt or spec.</summary>
  public IReadOnlyList<Finding> FindingsOrEmpty => Findings ?? [];

  public int Count(RunStatus status) => Rows.Count(r => r.Run.Status == status);
}

/// <summary>Builds the morning report of one night from its runs (REQ-006). Pure.</summary>
public static partial class MorningReport
{
  /// <param name="reportRunTypes">Run types at autonomy <c>report</c> (REQ-024): their open questions are findings.</param>
  public static MorningReportData Build(DateOnly night, IEnumerable<Run> runs, IReadOnlySet<string>? reportRunTypes = null)
  {
    reportRunTypes ??= new HashSet<string>();
    var rows = runs
      .Where(r => r.Night == night)
      .OrderBy(r => r.Id)
      .Select(r => new ReportRow(r, r.Result, r.Result?.FailureCategory))
      .ToList();

    var experiments = rows
      .Where(r => r.Run.ExperimentGroup is not null)
      .GroupBy(r => r.Run.ExperimentGroup!)
      .Select(g => new Experiment(g.Key, g.First().Run.TicketKey, g.ToList(), Better(g.ToList())))
      .ToList();

    var suggestions = rows
      .Where(r => r.Result is not null && !reportRunTypes.Contains(r.Run.RunType))
      .SelectMany(r => r.Result!.OpenQuestions.Select(q => new Suggestion(r.Run.TicketKey, r.Run.Id, q, TargetOf(q))))
      .ToList();

    var findings = rows
      .Where(r => r.Result is not null && r.Run.Status == RunStatus.Succeeded && reportRunTypes.Contains(r.Run.RunType))
      .SelectMany(r => r.Result!.OpenQuestions.Select(q => new Finding(r.Run.TicketKey, r.Run.Id, r.Run.RunType, q)))
      .ToList();

    return new MorningReportData(night, rows, experiments, suggestions, findings);
  }

  /// <summary>Where an open question points: AGENTS.md or a skill, the spec, or the prompt (REQ-006 business rule).</summary>
  public static string TargetOf(string question) =>
    RepositoryWords().IsMatch(question) ? "AGENTS.md or a skill"
    : BehaviourWords().IsMatch(question) ? "the spec"
    : "the prompt";

  private static ReportRow? Better(IReadOnlyList<ReportRow> runs) =>
    runs.Where(r => r.Run.Status == RunStatus.Succeeded && r.Result?.ScenariosTotal is > 0)
      .OrderByDescending(r => (double)r.Result!.ScenariosPassed!.Value / r.Result.ScenariosTotal!.Value)
      .ThenBy(r => r.Result!.TokenUsage.Sum(t => t.Tokens))
      .FirstOrDefault();

  [GeneratedRegex(@"\b(file|folder|build|test project|command|compile|dependency|package|AGENTS\.md|\.cs\b|\.csproj)", RegexOptions.IgnoreCase)]
  private static partial Regex RepositoryWords();

  [GeneratedRegex(@"\b(should|expected|which|when|what happens|is it|does it)\b", RegexOptions.IgnoreCase)]
  private static partial Regex BehaviourWords();
}
