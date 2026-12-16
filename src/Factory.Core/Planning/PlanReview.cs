using System.Text;
using Factory.Core.Configuration;
using Factory.Core.Domain;
using Factory.Core.Refinement;
using Factory.Core.Review;

namespace Factory.Core.Planning;

/// <summary>One of the five checks of the plan review, with what makes it fail.</summary>
/// <param name="Number">1 to 5, in the order of the workshop slide.</param>
public sealed record PlanCheck(int Number, string Label, bool Met, IReadOnlyList<string> Problems);

/// <summary>The file that sets a task's risk tier, and the risk zone it falls into (REQ-034 AC13).</summary>
public sealed record RiskSource(string File, RiskZone Zone);

/// <summary>
/// The plan review of Station 2 (REQ-034 AC3, AC4, AC9): five checks computed by code, the risk
/// tier of each task, and the plan as the bundle's <c>plan.md</c>. Pure: the same plan gives the
/// same result every time.
/// </summary>
public static class PlanReview
{
  public const string ScenariosCheck = "Every acceptance scenario maps to a task";
  public const string FilesCheck = "Files and modules are named";
  public const string SizeCheck = "Each task fits one context window and one commit";
  public const string TestCheck = "Each task has a test or check";
  public const string RiskCheck = "Risk, rollback and out of scope are written down, and no open question is left";

  /// <param name="rules">The names of the spec's rules, in order; rule 1 is the first.</param>
  public static IReadOnlyList<PlanCheck> Checks(ImplementationPlan plan, IReadOnlyList<string> rules) =>
  [
    Check(1, ScenariosCheck, ScenarioProblems(plan, rules)),
    Check(2, FilesCheck, FileProblems(plan)),
    Check(3, SizeCheck, plan.Tasks.Select((t, i) => (t, i)).Where(x => x.t.Size == TaskSize.L).Select(x => $"Task {x.i + 1} is size L: split it")),
    Check(4, TestCheck, plan.Tasks.Select((t, i) => (t, i)).Where(x => x.t.Check.Trim().Length == 0).Select(x => $"Task {x.i + 1} has no test or check")),
    Check(5, RiskCheck, RiskProblems(plan)),
  ];

  /// <summary>Whether every check is met, so a person may approve the plan (REQ-034 AC5).</summary>
  public static bool Passes(ImplementationPlan plan, IReadOnlyList<string> rules) => Checks(plan, rules).All(c => c.Met);

  /// <summary>The highest tier of the zones the task's files fall into; low when none does (REQ-034 AC3).</summary>
  public static RiskTier RiskOf(PlanTask task, IReadOnlyList<RiskZone> zones) =>
    RiskSourceOf(task, zones) is { } source ? ReviewRules.ToRisk(source.Zone.Tier) : RiskTier.Low;

  /// <summary>
  /// The file that sets the task's risk tier and the zone it falls into: the first file of the
  /// highest tier; <c>null</c> when no file falls into a zone (REQ-034 AC13).
  /// </summary>
  public static RiskSource? RiskSourceOf(PlanTask task, IReadOnlyList<RiskZone> zones) =>
    task.Files
      .Select(f => ReviewRules.ZoneOf(f, zones) is { } zone ? new RiskSource(f, zone) : null)
      .OfType<RiskSource>()
      .MaxBy(s => ReviewRules.ToRisk(s.Zone.Tier));

  /// <summary>The approved plan as the context bundle's <c>plan.md</c> (REQ-034 AC9).</summary>
  /// <summary>
  /// The files of the plan's tasks, each once, in task order: the bundle's <c>impact-files.txt</c>
  /// (REQ-034 AC9, ADR-0048).
  /// </summary>
  public static IReadOnlyList<string> Files(ImplementationPlan plan) =>
    plan.Tasks.SelectMany(t => t.Files).Select(f => f.Trim()).Where(f => f.Length > 0).Distinct(StringComparer.Ordinal).ToList();

  public static string Markdown(ImplementationPlan plan, IReadOnlyList<string> rules, IReadOnlyList<RiskZone> zones)
  {
    var text = new StringBuilder();
    text.Append("# Plan ").Append(plan.TicketKey).Append("\n\n");
    text.Append("Approved by ").Append(plan.ApprovedBy ?? "nobody yet").Append(". Work through the tasks in order; each ends with its check passing.\n");
    for (var i = 0; i < plan.Tasks.Count; i++)
    {
      var task = plan.Tasks[i];
      text.Append("\n## Task ").Append(i + 1).Append(": ").Append(task.Title).Append("\n\n");
      text.Append("- Size: ").Append(task.Size).Append(", risk: ").Append(RiskOf(task, zones).ToString().ToLowerInvariant()).Append('\n');
      text.Append("- Rules: ").Append(string.Join("; ", task.Rules.Select(r => r >= 1 && r <= rules.Count ? $"Rule {r}: {rules[r - 1]}" : $"Rule {r}"))).Append('\n');
      text.Append("- Files: ").Append(string.Join(", ", task.Files.Select(f => $"`{f}`"))).Append('\n');
      text.Append("- Check: ").Append(task.Check).Append('\n');
    }

    text.Append("\n## Risk\n\n").Append(plan.Risks.Trim()).Append('\n');
    text.Append("\n## Rollback\n\n").Append(plan.Rollback.Trim()).Append('\n');
    text.Append("\n## Out of scope\n\n").Append(plan.OutOfScope.Trim()).Append('\n');
    if (plan.Decisions.Count > 0)
    {
      // REQ-034 AC7: the answers to the plan's open questions bind the run like the spec does.
      text.Append("\n## Decisions\n\n");
      foreach (var decision in plan.Decisions)
      {
        text.Append("- ").Append(decision.Question.Trim()).Append("\n  Answer: ").Append(decision.Answer.Trim()).Append('\n');
      }
    }

    return text.ToString();
  }

  /// <summary>
  /// A file as the repository names it: forward slashes, no leading <c>./</c>, and relative to
  /// <paramref name="repository"/> when it is an absolute path inside it. An agent or a person on Windows
  /// writes <c>src\Thermostat.cs</c> or <c>C:\repo\src\Thermostat.cs</c>; both are <c>src/Thermostat.cs</c>.
  /// Anything else is left for check 2 to reject.
  /// </summary>
  /// <param name="repository">The local source repository, or <c>null</c> when it is not known.</param>
  public static string RepositoryPath(string file, string? repository = null)
  {
    var path = file.Trim().Trim('`').Trim().Replace('\\', '/');
    var root = repository?.Trim().Replace('\\', '/').TrimEnd('/');
    // Windows paths are case-insensitive, and an agent may spell the drive letter either way.
    if (root is { Length: > 0 } && path.StartsWith(root + "/", StringComparison.OrdinalIgnoreCase))
    {
      path = path[(root.Length + 1)..];
    }

    while (path.StartsWith("./", StringComparison.Ordinal))
    {
      path = path[2..];
    }

    return path;
  }

  /// <summary>
  /// A task as a person or the agent wrote it, trimmed: no blank file, each file as <see cref="RepositoryPath"/> names it
  /// and once, each rule once, rules in order.
  /// </summary>
  /// <param name="repository">The local source repository, so an absolute path inside it becomes relative; <c>null</c> when it is not known.</param>
  public static PlanTask Tidy(PlanTask task, string? repository = null) => new()
  {
    Title = task.Title.Trim(),
    Files = task.Files.Select(f => RepositoryPath(f, repository)).Where(f => f.Length > 0).Distinct(StringComparer.Ordinal).ToList(),
    Rules = task.Rules.Distinct().Order().ToList(),
    Check = task.Check.Trim(),
    Size = task.Size,
  };

  private static PlanCheck Check(int number, string label, IEnumerable<string> problems)
  {
    var list = problems.ToList();
    return new PlanCheck(number, label, list.Count == 0, list);
  }

  private static IEnumerable<string> ScenarioProblems(ImplementationPlan plan, IReadOnlyList<string> rules)
  {
    if (plan.Tasks.Count == 0)
    {
      yield return "The plan has no task";
    }

    for (var rule = 1; rule <= rules.Count; rule++)
    {
      if (!plan.Tasks.Any(t => t.Rules.Contains(rule)))
      {
        yield return $"Rule {rule} \"{rules[rule - 1]}\" has no task";
      }
    }

    for (var i = 0; i < plan.Tasks.Count; i++)
    {
      foreach (var unknown in plan.Tasks[i].Rules.Where(r => r < 1 || r > rules.Count))
      {
        yield return $"Task {i + 1} names rule {unknown}, which the spec does not have";
      }
    }
  }

  private static IEnumerable<string> FileProblems(ImplementationPlan plan)
  {
    for (var i = 0; i < plan.Tasks.Count; i++)
    {
      var task = plan.Tasks[i];
      if (task.Files.Count == 0)
      {
        yield return $"Task {i + 1} names no file";
      }

      foreach (var file in task.Files.Where(f => !RefinementConversation.IsRepositoryPath(f)))
      {
        yield return $"Task {i + 1}: \"{file}\" is not a relative repository path";
      }
    }
  }

  private static IEnumerable<string> RiskProblems(ImplementationPlan plan)
  {
    if (plan.Risks.Trim().Length == 0)
    {
      yield return "Risk is not written down";
    }

    if (plan.Rollback.Trim().Length == 0)
    {
      yield return "Rollback is not written down";
    }

    if (plan.OutOfScope.Trim().Length == 0)
    {
      yield return "Out of scope is not written down";
    }

    // REQ-034 AC7: the refinement is approved and takes no more answers; a person answers on the plan.
    if (plan.OpenQuestions.Count > 0)
    {
      yield return plan.OpenQuestions.Count == 1 ? "1 open question is left: answer it on the plan" : $"{plan.OpenQuestions.Count} open questions are left: answer them on the plan";
    }
  }
}
