using Factory.Core.Domain;

namespace Factory.Core.Refinement;

/// <summary>One check of the Definition of Ready.</summary>
public sealed record ReadyCheck(string Label, bool Met);

/// <summary>
/// Builds the draft from the answers and checks the Definition of Ready
/// (REQ-002 AC2, AC5, AC9; business rules). Pure.
/// </summary>
public static class RefinementDraft
{
  /// <summary>Fills spec, hidden scenarios and sub-tasks from the answers; marks the refinement Drafted.</summary>
  public static void Build(Domain.Refinement refinement, Ticket ticket)
  {
    var answers = refinement.Answers;
    refinement.HiddenScenarios = HiddenScenarios(ticket, answers);
    refinement.SubTasks = answers.Rules
        .Select(rule => new SubTask
        {
          Summary = rule.Name,
          Description = string.Join('\n', rule.Examples.Select(e => "- " + e)),
        })
        .ToList();
    refinement.Spec = Spec(ticket, answers, refinement.Context);
    refinement.State = RefinementState.Drafted;
  }

  /// <summary>
  /// One feature file per rule, named after the ticket (REQ-002 AC9). A new feature without a key
  /// yet uses <c>new</c>; its approval names them again after the created issue (REQ-037 AC8).
  /// </summary>
  public static List<HiddenScenario> HiddenScenarios(Ticket ticket, RefinementAnswers answers)
  {
    var key = ticket.Key.Length > 0 ? ticket.Key : "new";
    var names = GherkinExamples.FeatureFileNames(key, answers.Rules.Select(r => r.Name).ToList());
    return answers.Rules
        .Select((rule, i) => new HiddenScenario
        {
          FileName = names[i],
          Content = GherkinExamples.Feature(key, ticket.Summary, answers.Why, rule.Name, rule.Examples),
        })
        .ToList();
  }

  /// <summary>The spec in the shape of <c>factory/refinement/spec-template.md</c>.</summary>
  /// <param name="context">The context it was refined with, listed by kind and reference only (REQ-037 AC6).</param>
  public static string Spec(Ticket ticket, RefinementAnswers answers, IReadOnlyList<ContextItem>? context = null)
  {
    var lines = new List<string>
        {
            ticket.Key.Length > 0 ? $"# Spec: {ticket.Key} — {ticket.Summary}" : $"# Spec: {ticket.Summary}",
            "",
            "## Idea",
            "",
            answers.Idea,
            "",
            "## Why",
            "",
            answers.Why,
            "",
            "## Rules",
        };
    for (var i = 0; i < answers.Rules.Count; i++)
    {
      lines.Add("");
      lines.Add($"### Rule {i + 1}: {answers.Rules[i].Name}");
      lines.Add("");
      lines.AddRange(answers.Rules[i].Examples.Select(e => "- " + e));
    }

    if (context is { Count: > 0 })
    {
      lines.AddRange(["", "## Context", ""]);
      lines.AddRange(context.Select(c => $"- {RefinementContext.Label(c)}" + (c.Kind == ContextKind.File ? "" : $": {c.Title.ReplaceLineEndings(" ")}")));
    }

    lines.AddRange(["", "## Out of scope", "", "- Anything not covered by a rule above.", "", "## Open questions", "", "- None."]);
    return string.Join('\n', lines) + "\n";
  }

  /// <summary>The Definition of Ready, decided by the product owner on 2026-11-20.</summary>
  public static IReadOnlyList<ReadyCheck> DefinitionOfReady(Domain.Refinement refinement)
  {
    var rules = refinement.Answers.Rules;
    return
    [
        new ReadyCheck("Why it matters is written", refinement.Answers.Why.Trim().Length > 0),
            new ReadyCheck("At least one rule", rules.Count > 0),
            new ReadyCheck("Every rule has an example", rules.Count > 0 && rules.All(r => r.Examples.Count > 0 && r.Examples.All(e => GherkinExamples.ParseExample(e) is not null))),
            new ReadyCheck("At least one impact file", refinement.ImpactFiles.Count > 0 && refinement.ImpactFiles.All(RefinementConversation.IsRepositoryPath)),
        ];
  }

  /// <summary>The Jira comment written on approval: the spec and the sub-tasks, never a hidden scenario.</summary>
  public static string JiraComment(Domain.Refinement refinement, IReadOnlyList<string> subTaskKeys, string approvedBy)
  {
    var lines = new List<string> { $"Spec approved by {approvedBy} in the Software Factory.", "", refinement.Spec.TrimEnd(), "", "Sub-tasks:" };
    lines.AddRange(refinement.SubTasks.Select((t, i) => $"- {(i < subTaskKeys.Count ? subTaskKeys[i] + " " : "")}{t.Summary}"));
    lines.Add("");
    lines.Add($"Hidden acceptance scenarios: {refinement.HiddenScenarios.Count}, kept in the orchestrator.");
    return string.Join('\n', lines);
  }
}
