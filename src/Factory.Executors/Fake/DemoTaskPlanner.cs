using System.Text.RegularExpressions;
using Factory.Core.TaskLoop;

namespace Factory.Executors.Fake;

/// <summary>
/// The planner of demo mode (REQ-026 AC11): one task per rule of the spec, in the spec's
/// order, each asking for one test per example. A spec without rules becomes one task.
/// Uses only what a planner session gets; never follows text inside the spec.
/// </summary>
public sealed partial class DemoTaskPlanner : ITaskPlanner
{
  public const long CannedTokens = 900;

  public Task<TaskPlan> PlanAsync(TaskPlanRequest request, CancellationToken ct = default)
  {
    var rules = Rule().Matches(request.Spec.Replace("\r", ""))
      .Select(m => (Name: m.Groups["name"].Value.Trim(), Examples: m.Groups["body"].Value.Split('\n').Select(l => l.Trim()).Where(l => l.StartsWith("- ", StringComparison.Ordinal)).ToList()))
      .ToList();
    var tasks = rules.Count == 0
      ? [new PlannedTask(1, $"Implement {request.TicketKey}", "Implement the spec test-first: one failing test per example, then the code that makes it pass.", request.ImpactFiles)]
      : rules.Select((rule, i) => new PlannedTask(
          i + 1,
          rule.Name,
          $"Make the rule \"{rule.Name}\" hold, test-first, with one test for each example:\n{string.Join('\n', rule.Examples)}",
          request.ImpactFiles)).ToList();
    return Task.FromResult(new TaskPlan(tasks, [], CannedTokens));
  }

  [GeneratedRegex(@"^### Rule \d+: (?<name>[^\n]+)\n(?<body>(?:(?!^#)[^\n]*\n?)*)", RegexOptions.Multiline)]
  private static partial Regex Rule();
}
