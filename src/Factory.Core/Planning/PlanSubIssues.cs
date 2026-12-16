using Factory.Core.Configuration;
using Factory.Core.Domain;
using Factory.Core.Refinement;

namespace Factory.Core.Planning;

/// <summary>What a plan's approval writes to the tracker, or why it writes nothing (REQ-034 AC16).</summary>
/// <param name="SubIssues">The sub-issues to write, in order; empty when <paramref name="Reason"/> says why. After a withdrawn
/// approval also the earlier ones no longer in the plan (ADR-v4w9).</param>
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

  /// <summary>
  /// What approving a plan again writes after its approval was withdrawn (REQ-034 AC18, ADR-v4w9): the sub-issues of
  /// <paramref name="current"/>, each matched by its title (trimmed, case ignored, each earlier one once) to one of
  /// <paramref name="written"/>, whose key it keeps; a sub-issue without a match is new and has no key. The earlier
  /// ones written that match none follow, marked <see cref="PlanSubIssue.NoLongerInPlan"/>; no written one is dropped.
  /// </summary>
  public static SubIssuePlan Again(IReadOnlyList<PlanSubIssue> written, SubIssuePlan current)
  {
    var unmatched = written.ToList();
    var issues = new List<PlanSubIssue>();
    foreach (var issue in current.SubIssues)
    {
      var match = unmatched.FirstOrDefault(w => string.Equals(w.Summary.Trim(), issue.Summary.Trim(), StringComparison.OrdinalIgnoreCase));
      if (match is not null)
      {
        unmatched.Remove(match);
      }

      issues.Add(match is null
        ? new PlanSubIssue { Summary = issue.Summary, Description = issue.Description }
        : new PlanSubIssue { Summary = match.Summary, Description = match.Description, Key = match.Key });
    }

    // One never written is simply no longer written.
    issues.AddRange(unmatched.Where(w => w.Key is not null).Select(w => new PlanSubIssue { Summary = w.Summary, Description = w.Description, Key = w.Key, NoLongerInPlan = true }));
    return new SubIssuePlan(issues, current.From, issues.Any(i => !i.NoLongerInPlan) ? null : current.Reason);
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
