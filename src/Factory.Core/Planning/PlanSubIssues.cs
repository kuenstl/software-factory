using Factory.Core.Configuration;
using Factory.Core.Domain;
using Factory.Core.Refinement;

namespace Factory.Core.Planning;

/// <summary>What a plan's approval writes to the tracker, or why it writes nothing (REQ-034 AC16).</summary>
/// <param name="SubIssues">The sub-issues to write, in order; empty when <paramref name="Reason"/> says why.</param>
/// <param name="From">What they come from.</param>
/// <param name="Reason">Why there are none, as a sentence; <c>null</c> when there are some.</param>
public sealed record SubIssuePlan(IReadOnlyList<PlanSubIssue> SubIssues, SubIssueSource From, string? Reason);

/// <summary>
/// The sub-issues a plan's approval writes under the ticket (REQ-034 AC16, ADR-d6mj): one per task, one per rule
/// (the refinement draft's sub-tasks) or none, as <c>sub-issues.yaml</c> says, and only for a plan of at least
/// <see cref="SubIssuesConfig.MinTasks"/> tasks. Pure. A plan never holds a hidden example, so neither does a
/// sub-issue built from it.
/// </summary>
public static class PlanSubIssues
{
  /// <summary>The sub-issues of <paramref name="plan"/>, written from <paramref name="refinement"/>.</summary>
  public static SubIssuePlan For(ImplementationPlan plan, Domain.Refinement refinement, SubIssuesConfig rules)
  {
    if (rules.From == SubIssueSource.None)
    {
      return None(rules, "The team writes no sub-issues (sub-issues.yaml).");
    }

    // A refinement approved before ADR-d6mj created its sub-tasks then.
    if (refinement.SubTasks.Any(t => t.JiraKey is not null))
    {
      return None(rules, "The spec's approval already created them.");
    }

    if (plan.Tasks.Count < rules.MinTasks)
    {
      return None(rules, $"The plan has {plan.Tasks.Count} {(plan.Tasks.Count == 1 ? "task" : "tasks")}, fewer than {rules.MinTasks}: a small change needs none.");
    }

    var issues = rules.From == SubIssueSource.Rules
      ? refinement.SubTasks.Select(t => new PlanSubIssue { Summary = t.Summary, Description = t.Description }).ToList()
      : plan.Tasks.Select(t => FromTask(t, refinement.Answers.Rules)).ToList();
    return issues.Count == 0 ? None(rules, "The spec has no rules.") : new SubIssuePlan(issues, rules.From, null);
  }

  /// <summary>A task's sub-issue: its title, then the rules it covers, its files, its check and its size.</summary>
  public static PlanSubIssue FromTask(PlanTask task, IReadOnlyList<RuleAnswer> rules)
  {
    var lines = new List<string>();
    foreach (var number in task.Rules)
    {
      lines.Add(number >= 1 && number <= rules.Count ? $"- Rule {number}: {rules[number - 1].Display}" : $"- Rule {number}");
    }

    lines.AddRange(task.Files.Select(f => $"- File: {f}"));
    if (task.Check.Trim().Length > 0)
    {
      lines.Add($"- Check: {task.Check.Trim()}");
    }

    lines.Add($"- Size: {task.Size}");
    return new PlanSubIssue { Summary = RefinementDraft.ShortSummary(task.Title.Trim()), Description = string.Join('\n', lines) };
  }

  private static SubIssuePlan None(SubIssuesConfig rules, string reason) => new([], rules.From, reason);
}
