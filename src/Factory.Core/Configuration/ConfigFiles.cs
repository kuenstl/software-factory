namespace Factory.Core.Configuration;

// The YAML shapes of factory/*.yaml. Every property is nullable so a missing
// value becomes a validation problem instead of a silent default. Unknown keys
// are rejected by the deserializer (typos surface as problems).

internal sealed class RunTypesFile
{
  public Dictionary<string, RunTypeEntry?>? RunTypes { get; set; }

  public string? DefaultRunType { get; set; }

  public string? ReviewFixRunType { get; set; }
}

internal sealed class RunTypeEntry
{
  public string? Description { get; set; }
  public string? Prompt { get; set; }
  public string? DefaultPromptVersion { get; set; }
  public string? TestCommand { get; set; }
  public List<string>? DefinitionOfDone { get; set; }
  public List<string>? AllowedTools { get; set; }
  public List<string>? DeniedTools { get; set; }
  public List<string>? ProtectedPaths { get; set; }
  public int? MaxPatchLines { get; set; }
  public string? Autonomy { get; set; }
  public bool? VerifyFailToPass { get; set; }
  public bool? VerifyPassToPass { get; set; }
  public bool? MutationTesting { get; set; }
  public int? MutationThreshold { get; set; }
  public string? Model { get; set; }
  public List<string>? IssueTypes { get; set; }
  public int? CriticRounds { get; set; }
  public List<string>? Skills { get; set; }
  public BudgetEntry? Budget { get; set; }
}

internal sealed class BudgetEntry
{
  public int? MaxTokens { get; set; }
  public decimal? MaxAiCredits { get; set; }

  /// <summary>
  /// Read and ignored (ADR-2ksp): GitHub bills Copilot in AI Credits since June 2026. A team's copy of
  /// <c>factory/</c> from before keeps loading; its runs are limited by tokens and the timeout.
  /// </summary>
  public int? MaxPremiumRequests { get; set; }
  public int? TimeoutMinutes { get; set; }
  public int? MaxToolCalls { get; set; }
  public int? RepeatsWithoutChange { get; set; }
}

internal sealed class SubIssuesFile
{
  public string? From { get; set; }
  public int? MinTasks { get; set; }
}

internal sealed class PlanningToolsFile
{
  public List<string>? AllowedTools { get; set; }
  public List<string>? DeniedTools { get; set; }
}

internal sealed class BudgetsFile
{
  public NightEntry? Night { get; set; }
  public BudgetEntry? DefaultRunBudget { get; set; }
}

internal sealed class NightEntry
{
  public string? Start { get; set; }
  public string? End { get; set; }
  public int? MaxRunsPerNight { get; set; }
  public int? MaxParallelRuns { get; set; }
  public bool? WaitForSharedFiles { get; set; }
}

internal sealed class RiskZonesFile
{
  public List<RiskZoneEntry?>? Zones { get; set; }

  public List<string>? AutoPost { get; set; }
}

internal sealed class RiskZoneEntry
{
  public List<string>? Paths { get; set; }
  public string? Tier { get; set; }
  public string? Reason { get; set; }
}
