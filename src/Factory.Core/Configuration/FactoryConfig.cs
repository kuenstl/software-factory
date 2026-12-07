using Factory.Core.Bundles;

namespace Factory.Core.Configuration;

/// <summary>
/// The team's factory configuration, loaded from <c>factory/</c> by
/// <see cref="FactoryConfigLoader"/> (REQ-010). Immutable: a new load reads
/// the files again.
/// </summary>
/// <param name="Directory">The <c>factory/</c> folder it was read from.</param>
/// <param name="AutoPost"><c>autoPost</c> of <c>risk-zones.yaml</c>.</param>
/// <param name="Version">The git commit of the folder (see <see cref="IConfigVersionSource"/>).</param>
/// <param name="TaskLoop">The documents of <c>task-loop/</c>; <c>null</c> when no run type is a task loop (REQ-026).</param>
public sealed record FactoryConfig(
  string Directory,
  string Version,
  IReadOnlyDictionary<string, RunTypeConfig> RunTypes,
  BudgetsConfig Budgets,
  IReadOnlyList<RiskZone> RiskZones,
  IReadOnlyList<ZoneTier>? AutoPost = null,
  TaskLoopDocuments? TaskLoop = null)
{
  /// <summary>Tiers whose kept review findings are posted without a click (REQ-007 AC13); empty by default.</summary>
  public IReadOnlyList<ZoneTier> AutoPostTiers => AutoPost ?? [];

  /// <summary>The run type, or an exception naming the known ones.</summary>
  public RunTypeConfig RunType(string name) =>
    RunTypes.TryGetValue(name, out var runType)
      ? runType
      : throw new KeyNotFoundException($"Run type '{name}' is not in run-types.yaml (known: {string.Join(", ", RunTypes.Keys)})");
}

/// <summary>One entry of <c>run-types.yaml</c>.</summary>
/// <param name="PromptTemplates">Template text by version, e.g. <c>v1</c>, <c>v2</c>.</param>
/// <param name="Skills">Paths relative to <c>factory/</c>, e.g. <c>skills/csharp-conventions.md</c>.</param>
/// <param name="TaskLoop">Set when the run type runs as a task loop (REQ-026 AC1); <c>null</c> runs one session.</param>
public sealed record RunTypeConfig(
  string Name,
  string Description,
  string Prompt,
  string DefaultPromptVersion,
  IReadOnlyDictionary<string, string> PromptTemplates,
  string TestCommand,
  IReadOnlyList<string> DefinitionOfDone,
  IReadOnlyList<string> AllowedTools,
  IReadOnlyList<string> DeniedTools,
  IReadOnlyList<string> ProtectedPaths,
  int MaxPatchLines,
  IReadOnlyList<string> Skills,
  RunBudget Budget,
  TaskLoopSettings? TaskLoop = null);

/// <summary><c>taskLoop</c> of a run type (REQ-026).</summary>
/// <param name="MaxTasks">A plan with more tasks ends the run Blocked.</param>
/// <param name="MaxFixRounds">Fix rounds per task; 0 reviews without fixing.</param>
public sealed record TaskLoopSettings(int MaxTasks, int MaxFixRounds)
{
  public const int DefaultMaxTasks = 8;
  public const int DefaultMaxFixRounds = 2;
}

/// <summary>The instructions of the task loop, read from <c>factory/task-loop/</c> (REQ-026 AC2–AC4).</summary>
/// <param name="Planner"><c>planner.md</c>: instructions of the planner session.</param>
/// <param name="Implementer"><c>implementer.md</c>: the prompt template of every task session.</param>
/// <param name="Reviewer"><c>task-reviewer.md</c>: instructions of the task reviewer session.</param>
public sealed record TaskLoopDocuments(string Planner, string Implementer, string Reviewer)
{
  public const string PlannerFile = "task-loop/planner.md";
  public const string ImplementerFile = "task-loop/implementer.md";
  public const string ReviewerFile = "task-loop/task-reviewer.md";
}

/// <summary><c>budgets.yaml</c>.</summary>
public sealed record BudgetsConfig(NightWindow Night, RunBudget DefaultRunBudget);

/// <summary>When planned runs may start, and how many.</summary>
public sealed record NightWindow(TimeOnly Start, TimeOnly End, int MaxRunsPerNight, int MaxParallelRuns);

/// <summary>Risk tiers of <c>risk-zones.yaml</c>.</summary>
public enum ZoneTier
{
  Low,
  Medium,
  High,
}

/// <summary>One entry of <c>risk-zones.yaml</c>: path globs that put a hunk in a tier.</summary>
public sealed record RiskZone(IReadOnlyList<string> Paths, ZoneTier Tier, string Reason);

/// <summary>A problem found while loading <c>factory/</c>.</summary>
/// <param name="File">Path relative to <c>factory/</c>, with forward slashes.</param>
/// <param name="Line">1-based line, when known (YAML syntax errors).</param>
public sealed record ConfigProblem(string File, int? Line, string Message)
{
  public override string ToString() => Line is null ? $"{File}: {Message}" : $"{File}:{Line}: {Message}";
}

/// <summary>Thrown when a bundle is requested from an invalid configuration.</summary>
public sealed class InvalidFactoryConfigException(IReadOnlyList<ConfigProblem> problems)
  : Exception("The factory configuration is invalid:" + Environment.NewLine + string.Join(Environment.NewLine, problems))
{
  public IReadOnlyList<ConfigProblem> Problems { get; } = problems;
}
