namespace Factory.Core.Domain;

/// <summary>
/// The latest risk-based review of one factory pull request (REQ-007): its hunks
/// sorted by risk. The kept findings are <see cref="ReviewFinding"/> rows.
/// </summary>
public class PullRequestReview
{
  public int Id { get; set; }

  public string ProjectKey { get; set; } = "";

  public string RepositorySlug { get; set; } = "";

  public int PullRequestId { get; set; }

  public string Title { get; set; } = "";

  public string FromBranch { get; set; } = "";

  public int? RunId { get; set; }

  public string TicketKey { get; set; } = "";

  /// <summary>Hunks in board order: highest risk first.</summary>
  public List<ReviewedHunk> Hunks { get; set; } = [];

  /// <summary>Findings only one pass reported.</summary>
  public int DroppedFindings { get; set; }

  public DateTimeOffset ReviewedAt { get; set; }
}

/// <summary>One hunk of a reviewed pull request.</summary>
public class ReviewedHunk
{
  public string FilePath { get; set; } = "";

  /// <summary>The hunk as diff text.</summary>
  public string Diff { get; set; } = "";

  /// <summary>The enclosing member's name, or empty.</summary>
  public string ContextName { get; set; } = "";

  /// <summary>The context with line numbers.</summary>
  public string Context { get; set; } = "";

  public RiskTier Tier { get; set; }

  /// <summary>Where the tier came from: <c>zone: …</c>, <c>reviewer</c> or <c>size</c>.</summary>
  public string TierSource { get; set; } = "";

  /// <summary>The tier the reviewer proposed, if any; the zone may have overruled it.</summary>
  public RiskTier? ReviewerTier { get; set; }

  public List<string> Categories { get; set; } = [];

  public List<string> Signals { get; set; } = [];

  public int ChangedLines { get; set; }

  /// <summary>The lines of the new file the hunk changes; decided findings are matched to hunks by them.</summary>
  public int FromLine { get; set; }

  public int ToLine { get; set; }

  public string SpecSection { get; set; } = "";
}
