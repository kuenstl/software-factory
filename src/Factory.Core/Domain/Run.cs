namespace Factory.Core.Domain;

public enum RunStatus
{
  /// <summary>Started and waiting for a free slot (REQ-004 AC4).</summary>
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

  /// <summary>The approved <see cref="ImplementationPlan"/> the run works from (REQ-003 AC4); <c>null</c> for a report run.</summary>
  public int? PlanId { get; set; }

  /// <summary>A key of <c>factory/run-types.yaml</c>, e.g. <c>implement-ticket</c>.</summary>
  public string RunType { get; set; } = "";

  /// <summary>The prompt template version, e.g. <c>v2</c>.</summary>
  public string PromptVersion { get; set; } = "";

  /// <summary>The <see cref="Execution.IExecutor.Name"/> that runs (or ran) it.</summary>
  public string Executor { get; set; } = "";

  public RunStatus Status { get; set; }

  /// <summary>Earliest start; <c>null</c> means "start now". No longer set: every run starts now (ADR-0040).</summary>
  public DateTimeOffset? NotBefore { get; set; }

  /// <summary>The night the run counts toward; it holds the limit on runs per night (REQ-003).</summary>
  public DateOnly Night { get; set; }

  public string? ExperimentGroup { get; set; }

  /// <summary>
  /// For a review fix run (REQ-nj7d): the run whose pull request it changes. <c>null</c> for every other run.
  /// </summary>
  public int? FixOfRunId { get; set; }

  /// <summary>
  /// For a review fix run: the head of the pull request's branch when a person started the fix, the commit the
  /// reviewer judged. The run fails without pushing when the branch is no longer there (REQ-nj7d AC5).
  /// </summary>
  public string? FixHeadCommit { get; set; }

  /// <summary>The git commit of <c>factory/</c> used for this run, for reproducibility.</summary>
  public string? FactoryConfigCommit { get; set; }

  /// <summary>Where the context bundle of this run is stored (for replay).</summary>
  public string? BundlePath { get; set; }

  /// <summary>
  /// The SHA-256 of the run's evidence bundle, recorded when it was written (REQ-j3p3 AC2); <c>null</c> while the run
  /// has none.
  /// </summary>
  public string? EvidenceSha256 { get; set; }

  /// <summary>When the evidence bundle was written; <c>null</c> while the run has none.</summary>
  public DateTimeOffset? EvidenceWrittenAt { get; set; }

  /// <summary>The evidence bundle's size in bytes.</summary>
  public long? EvidenceSize { get; set; }

  /// <summary>The files the run did not produce, as "path: reason" (REQ-j3p3 AC3).</summary>
  public List<string> EvidenceMissing { get; set; } = [];

  /// <summary>Why the evidence bundle was not stored (REQ-j3p3 AC4); <c>null</c> otherwise.</summary>
  public string? EvidenceRefusal { get; set; }

  /// <summary>
  /// When the factory removed the run's context bundle, trajectory and evidence bundle because the run was older
  /// than <c>Factory:Retention:Days</c> (REQ-h8t7); <c>null</c> while they are kept. The recorded
  /// <see cref="EvidenceSha256"/> stays.
  /// </summary>
  public DateTimeOffset? DataRemovedAt { get; set; }

  public string PlannedBy { get; set; } = "";

  public DateTimeOffset CreatedAt { get; set; }

  public DateTimeOffset? StartedAt { get; set; }

  public DateTimeOffset? FinishedAt { get; set; }

  /// <summary>
  /// When a person marked the report of a failed, rejected, cancelled or blocked run as read (REQ-016 AC7);
  /// <c>null</c> while it is unread. A read report no longer waits on the overview.
  /// </summary>
  public DateTimeOffset? ReportReadAt { get; set; }

  /// <summary>Who marked the report as read; <c>null</c> while it is unread.</summary>
  public string? ReportReadBy { get; set; }

  public RunResult? Result { get; set; }
}
