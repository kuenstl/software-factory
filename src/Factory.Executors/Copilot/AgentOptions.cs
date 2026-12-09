namespace Factory.Executors.Copilot;

/// <summary>
/// What every agent runtime on the orchestrator VM is configured with: the Copilot SDK
/// (<see cref="CopilotSdkOptions"/>) and Claude (<see cref="Claude.ClaudeOptions"/>, ADR-0039).
/// The executor, the refinement agent and the reviewer read only these.
/// </summary>
public abstract class AgentOptions
{
  /// <summary>Registers the executor; off by default because it needs a login or a key.</summary>
  public bool Enabled { get; set; }

  /// <summary>Model id; <c>null</c> lets the runtime choose.</summary>
  public string? Model { get; set; }

  /// <summary>Model of the review's second pass (REQ-007 AC4); <c>null</c> uses <see cref="Model"/> with the reordered prompt only.</summary>
  public string? ReviewSecondPassModel { get; set; }

  /// <summary>Upper bound for the test command after the agent finished.</summary>
  public TimeSpan TestTimeout { get; set; } = TimeSpan.FromMinutes(15);
}
