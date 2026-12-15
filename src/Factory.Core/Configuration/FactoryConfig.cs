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
/// <param name="DefaultRunType"><c>defaultRunType</c> of <c>run-types.yaml</c>: the run type of a ticket whose issue type
/// no run type lists (REQ-010 AC10); <c>null</c> without one.</param>
/// <param name="ReviewFixRunType"><c>reviewFixRunType</c> of <c>run-types.yaml</c>: the run type the review board's
/// "Fix accepted findings" starts (REQ-nj7d AC1); <c>null</c> without one, and then the board offers no fix.</param>
/// <param name="CriticFixPrompt">The template <c>review/fix-critics.md</c> of a critic round (REQ-mj26 AC1); <c>null</c> without the file.</param>
public sealed record FactoryConfig(
  string Directory,
  string Version,
  IReadOnlyDictionary<string, RunTypeConfig> RunTypes,
  BudgetsConfig Budgets,
  IReadOnlyList<RiskZone> RiskZones,
  IReadOnlyList<ZoneTier>? AutoPost = null,
  string? DefaultRunType = null,
  string? ReviewFixRunType = null,
  SubIssuesConfig? SubIssues = null,
  PlanningToolsConfig? PlanningToolRules = null,
  string? CriticFixPrompt = null)
{
  /// <summary>The planning agent's tools (REQ-034 AC17): <c>planning-tools.yaml</c>, or read-only without it.</summary>
  public PlanningToolsConfig PlanningTools => PlanningToolRules ?? PlanningToolsConfig.Default;

  /// <summary>The sub-issues a plan's approval writes (REQ-034 AC16): <c>sub-issues.yaml</c>, or its defaults without the file.</summary>
  public SubIssuesConfig SubIssueRules => SubIssues ?? SubIssuesConfig.Default;

  /// <summary>Tiers whose kept review findings are posted without a click (REQ-007 AC13); empty by default.</summary>
  public IReadOnlyList<ZoneTier> AutoPostTiers => AutoPost ?? [];

  /// <summary>The run type, or an exception naming the known ones.</summary>
  public RunTypeConfig RunType(string name) =>
    RunTypes.TryGetValue(name, out var runType)
      ? runType
      : throw new KeyNotFoundException($"Run type '{name}' is not in run-types.yaml (known: {string.Join(", ", RunTypes.Keys)})");
}

/// <summary>
/// How far the factory takes a run of a run type on its own (REQ-024, ADR-0023). There is no
/// level above <see cref="PullRequest"/>: merging is always a person's decision.
/// </summary>
public enum Autonomy
{
  /// <summary>The agent only reports; any change to the code is rejected. No approved refinement needed, nothing written outside the factory.</summary>
  Report,

  /// <summary>A verified patch is pushed to a branch and named in Jira; a person decides whether to open a pull request.</summary>
  Branch,

  /// <summary>Branch, pull request, Jira comment and the risk-based review (the default).</summary>
  PullRequest,
}

/// <summary>One entry of <c>run-types.yaml</c>.</summary>
/// <param name="PromptTemplates">Template text by version, e.g. <c>v1</c>, <c>v2</c>.</param>
/// <param name="Skills">Paths relative to <c>factory/</c>, e.g. <c>skills/csharp-conventions.md</c>.</param>
/// <param name="Autonomy"><c>autonomy</c>: <c>report</c>, <c>branch</c> or <c>pull-request</c> (default).</param>
/// <param name="VerifyFailToPass"><c>verifyFailToPass</c>: verification runs the hidden scenarios on the base commit
/// first, and at least one must fail there and pass with the patch (REQ-027).</param>
/// <param name="VerifyPassToPass"><c>verifyPassToPass</c>: verification runs the hidden scenarios and the patch's test files
/// on the base commit first; all must pass there, and the scenarios with the patch (REQ-022 AC8, ADR-yg8h).</param>
/// <param name="Model"><c>model</c>: the model id the executor asks for; <c>null</c> keeps the executor's own setting (REQ-010 AC9).</param>
/// <param name="IssueTypes"><c>issueTypes</c>: Jira issue types that pick this run type (REQ-010 AC10).</param>
/// <param name="Mutation"><c>mutationTesting</c> and <c>mutationThreshold</c>: verification mutation-tests the changed
/// source files (REQ-bgg8); <c>null</c> without <c>mutationTesting: true</c>.</param>
/// <param name="CriticRounds"><c>criticRounds</c>: the most fix rounds the critics may ask for before the pull request
/// (REQ-mj26 AC1), 0 to <see cref="Review.CriticRules.MaxRounds"/>; 0 runs no critic before the pull request.</param>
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
  Autonomy Autonomy = Autonomy.PullRequest,
  bool VerifyFailToPass = false,
  string? Model = null,
  IReadOnlyList<string>? IssueTypes = null,
  bool VerifyPassToPass = false,
  Verification.MutationSettings? Mutation = null,
  int CriticRounds = 0)
{
  /// <summary><c>issueTypes</c>: the Jira issue types whose approved plans start a run of this type (REQ-010 AC10).</summary>
  public IReadOnlyList<string> IssueTypeNames => IssueTypes ?? [];

  /// <summary>The level as written in <c>run-types.yaml</c>.</summary>
  public static string AutonomyName(Autonomy autonomy) => autonomy switch
  {
    Autonomy.Report => "report",
    Autonomy.Branch => "branch",
    _ => "pull-request",
  };
}

/// <summary>What the sub-issues a plan's approval writes come from (REQ-034 AC16, ADR-d6mj).</summary>
public enum SubIssueSource
{
  /// <summary>One per task of the plan (<c>plan-tasks</c>, the default).</summary>
  PlanTasks,

  /// <summary>One per rule of the spec: the refinement draft's sub-tasks (<c>rules</c>).</summary>
  Rules,

  /// <summary>No sub-issues (<c>none</c>).</summary>
  None,
}

/// <summary>The optional <c>sub-issues.yaml</c> (REQ-010 AC11, ADR-d6mj).</summary>
/// <param name="From"><c>from</c>: what the sub-issues come from.</param>
/// <param name="MinTasks"><c>minTasks</c>: the fewest tasks a plan needs to get sub-issues.</param>
public sealed record SubIssuesConfig(SubIssueSource From, int MinTasks)
{
  /// <summary>Without <c>sub-issues.yaml</c>: one per task, for a plan of at least 2 tasks.</summary>
  public static SubIssuesConfig Default { get; } = new(SubIssueSource.PlanTasks, 2);

  /// <summary>The YAML spelling of a source: <c>plan-tasks</c>, <c>rules</c> or <c>none</c>.</summary>
  public static string Spelling(SubIssueSource source) => source switch
  {
    SubIssueSource.PlanTasks => "plan-tasks",
    SubIssueSource.Rules => "rules",
    _ => "none",
  };
}

/// <summary>The optional <c>planning-tools.yaml</c> (REQ-010 AC12, ADR-zw5m): the tools of the planning agent's sessions.</summary>
/// <param name="AllowedTools"><c>allowedTools</c>: <c>read</c>, <c>shell</c> or <c>shell(&lt;command&gt;)</c>; never <c>write</c>.</param>
/// <param name="DeniedTools"><c>deniedTools</c>: the same, or <c>write</c> and <c>url</c>.</param>
public sealed record PlanningToolsConfig(IReadOnlyList<string> AllowedTools, IReadOnlyList<string> DeniedTools)
{
  /// <summary>Without <c>planning-tools.yaml</c>: the agent may only read (ADR-0040).</summary>
  public static PlanningToolsConfig Default { get; } = new(["read"], []);
}

/// <summary><c>budgets.yaml</c>.</summary>
public sealed record BudgetsConfig(NightWindow Night, RunBudget DefaultRunBudget);

/// <summary>When planned runs may start, and how many.</summary>
/// <param name="WaitForSharedFiles">Whether a run waits for another ticket's run that changes the same files (REQ-bzw6 AC7, ADR-c4wf); off unless <c>night.waitForSharedFiles</c> is true.</param>
public sealed record NightWindow(TimeOnly Start, TimeOnly End, int MaxRunsPerNight, int MaxParallelRuns, bool WaitForSharedFiles = false);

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
