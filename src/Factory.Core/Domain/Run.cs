namespace Factory.Core.Domain;

public enum RunStatus
{
  /// <summary>Waiting for the night window (or for a free slot when started now).</summary>
  Planned,
  Running,

  /// <summary>The executor produced a patch that passed the patch guard.</summary>
  Succeeded,
  Failed,

  /// <summary>The patch guard rejected the patch; nothing was pushed.</summary>
  Rejected,
  Cancelled,
}

/// <summary>
/// One planned or executed agent run for one ticket, run type and prompt
/// version (REQ-003). Two runs of the same ticket that share an
/// <see cref="ExperimentGroup"/> form an A/B comparison.
/// </summary>
public class Run
{
  public int Id { get; set; }

  public string TicketKey { get; set; } = "";

  public int? RefinementId { get; set; }

  /// <summary>A key of <c>factory/run-types.yaml</c>, e.g. <c>implement-ticket</c>.</summary>
  public string RunType { get; set; } = "";

  /// <summary>The prompt template version, e.g. <c>v2</c>.</summary>
  public string PromptVersion { get; set; } = "";

  /// <summary>The <see cref="Execution.IExecutor.Name"/> that runs (or ran) it.</summary>
  public string Executor { get; set; } = "";

  public RunStatus Status { get; set; }

  /// <summary>Earliest start; <c>null</c> means "start now".</summary>
  public DateTimeOffset? NotBefore { get; set; }

  /// <summary>The night the run belongs to; groups runs in the morning report.</summary>
  public DateOnly Night { get; set; }

  public string? ExperimentGroup { get; set; }

  /// <summary>The git commit of <c>factory/</c> used for this run, for reproducibility.</summary>
  public string? FactoryConfigCommit { get; set; }

  /// <summary>Where the context bundle of this run is stored (for replay).</summary>
  public string? BundlePath { get; set; }

  public string PlannedBy { get; set; } = "";

  public DateTimeOffset CreatedAt { get; set; }

  public DateTimeOffset? StartedAt { get; set; }

  public DateTimeOffset? FinishedAt { get; set; }

  public RunResult? Result { get; set; }
}
