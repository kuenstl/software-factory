namespace Factory.Core.Domain;

/// <summary>Risk tier of a hunk. A tier from <c>risk-zones.yaml</c> always wins over the AI's.</summary>
public enum RiskTier
{
  Low,
  Medium,
  High,
}

public enum FindingSeverity
{
  Info,
  Minor,
  Major,
  Critical,
}

/// <summary>How sure the reviewer is of a finding (REQ-007). Low-confidence findings are hidden on the board by default.</summary>
public enum FindingConfidence
{
  Low,
  Medium,
  High,
}

public enum FindingStatus
{
  Open,
  Accepted,
  Dismissed,

  /// <summary>Posted to Bitbucket as a line comment.</summary>
  Posted,

  /// <summary>An accepted finding a review fix run addressed and pushed (REQ-nj7d AC6); it is not posted.</summary>
  Fixed,
}

/// <summary>A finding of the risk-based review on one line of a pull request (REQ-007).</summary>
public class ReviewFinding
{
  public int Id { get; set; }

  public string ProjectKey { get; set; } = "";

  public string RepositorySlug { get; set; } = "";

  public int PullRequestId { get; set; }

  public string FilePath { get; set; } = "";

  public int Line { get; set; }

  public RiskTier Tier { get; set; }

  public FindingSeverity Severity { get; set; }

  /// <summary>The lower of the two passes' confidences.</summary>
  public FindingConfidence Confidence { get; set; } = FindingConfidence.High;

  public string Reason { get; set; } = "";

  public FindingStatus Status { get; set; }

  /// <summary>bug risk, missing tests or spec deviation.</summary>
  public string Category { get; set; } = "";

  /// <summary>The hunk's position on the board of its <see cref="PullRequestReview"/>; -1 when the latest diff has no hunk for it.</summary>
  public int HunkIndex { get; set; }

  public string? PostedBy { get; set; }

  /// <summary>The Bitbucket comment id once posted.</summary>
  public long? PostedCommentId { get; set; }

  public string? DecidedBy { get; set; }

  /// <summary>The latest review fix run that took the finding (REQ-nj7d); <c>null</c> before any.</summary>
  public int? FixRunId { get; set; }

  /// <summary>Why a person must decide the finding, from the critic rounds before the pull request (REQ-mj26 AC9); <c>null</c> otherwise.</summary>
  public string? Escalation { get; set; }

  /// <summary>
  /// The finding's line and up to 2 lines around it as the reviewed file had them (REQ-007 AC15, ADR-h9xg); empty when
  /// the file could not be read.
  /// </summary>
  public string Snippet { get; set; } = "";

  /// <summary>When a later review found the posted finding's lines changed (REQ-007 AC15); <c>null</c> until then.</summary>
  public DateTimeOffset? ActedOnAt { get; set; }

  public DateTimeOffset CreatedAt { get; set; }
}
