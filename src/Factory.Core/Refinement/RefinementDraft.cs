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
    var names = GherkinExamples.FeatureFileNames(ticket.Key, answers.Rules.Select(r => r.Name).ToList());
    refinement.HiddenScenarios = answers.Rules
        .Select((rule, i) => new HiddenScenario
        {
          FileName = names[i],
          Content = GherkinExamples.Feature(ticket.Key, ticket.Summary, answers.Why, rule.Name, rule.Examples),
        })
        .ToList();
    refinement.SubTasks = answers.Rules
        .Select(rule => new SubTask
        {
          Summary = rule.Name,
          Description = string.Join('\n', rule.Examples.Select(e => "- " + e)),
        })
        .ToList();
    refinement.Spec = Spec(ticket, answers);
    refinement.State = RefinementState.Drafted;
  }

  /// <summary>The spec in the shape of <c>factory/refinement/spec-template.md</c>.</summary>
  public static string Spec(Ticket ticket, RefinementAnswers answers)
  {
    var lines = new List<string>
        {
            $"# Spec: {ticket.Key} — {ticket.Summary}",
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
