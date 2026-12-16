namespace Factory.Core.Domain;

/// <summary>Where a plan stands (REQ-034).</summary>
public enum PlanState
{
  /// <summary>Written by the agent; editable, not yet approved.</summary>
  Drafted,

  /// <summary>A person approved it after the five checks passed; runs can start from it.</summary>
  Approved,
}

/// <summary>How big a task is (REQ-034 AC2). <see cref="L"/> does not fit one context window and one commit.</summary>
public enum TaskSize
{
  S,
  M,
  L,
}

/// <summary>
/// The implementation plan of one approved refinement (REQ-034, ADR-0040): the research
/// findings, the tasks and the texts the plan review checks. It never holds a hidden scenario.
/// </summary>
public class ImplementationPlan
{
  public int Id { get; set; }

  public string TicketKey { get; set; } = "";

  /// <summary>The approved refinement the plan was written from.</summary>
  public int RefinementId { get; set; }

  public PlanState State { get; set; }

  /// <summary>
  /// The run type the plan starts when it is approved (REQ-034 AC11, ADR-0051): picked from the
  /// ticket's issue type when the plan is written, changeable while the plan is a draft.
  /// </summary>
  public string RunType { get; set; } = "";

  /// <summary>The research step's findings (Markdown): files, patterns, risks in the code.</summary>
  public string Research { get; set; } = "";

  public List<PlanTask> Tasks { get; set; } = [];

  /// <summary>What could go wrong, and where.</summary>
  public string Risks { get; set; } = "";

  /// <summary>How the change is undone if it goes wrong.</summary>
  public string Rollback { get; set; } = "";

  public string OutOfScope { get; set; } = "";

  /// <summary>Questions the plan cannot answer yet; a person answers them on the plan (REQ-034 AC7).</summary>
  public List<string> OpenQuestions { get; set; } = [];

  /// <summary>
  /// The open questions a person answered on the plan (REQ-034 AC7): the refinement is approved and
  /// takes no more answers, so they are part of the plan the run works from.
  /// </summary>
  public List<PlanDecision> Decisions { get; set; } = [];

  /// <summary>
  /// The sub-issues approval writes under the ticket (REQ-034 AC16, ADR-d6mj), fixed before the first
  /// write; each has its key once written, so a retried approval writes nothing twice. Empty until
  /// approval, and for a plan that gets none.
  /// </summary>
  public List<PlanSubIssue> SubIssues { get; set; } = [];

  /// <summary>Whether an approval already wrote a sub-issue.</summary>
  public bool WroteToTracker => SubIssues.Any(s => s.Key is not null);

  /// <summary>
  /// Whether an approval stopped half-way: it wrote some sub-issues but not all. The plan cannot be edited until
  /// approving again finishes the list (REQ-034 AC16). A plan whose approval wrote them all and was withdrawn
  /// (AC18, ADR-ky3x) can be edited again.
  /// </summary>
  public bool ApprovalUnfinished => WroteToTracker && SubIssues.Any(s => s.Key is null);

  public string CreatedBy { get; set; } = "";

  public DateTimeOffset CreatedAt { get; set; }

  public string? ApprovedBy { get; set; }

  public DateTimeOffset? ApprovedAt { get; set; }
}

/// <summary>An open question of a plan and a person's answer to it (REQ-034 AC7).</summary>
public class PlanDecision
{
  public string Question { get; set; } = "";

  public string Answer { get; set; } = "";

  public string AnsweredBy { get; set; } = "";
}

/// <summary>A tracker sub-issue (Jira sub-task, GitHub sub-issue) a plan's approval writes (REQ-034 AC16).</summary>
public class PlanSubIssue
{
  public string Summary { get; set; } = "";

  public string Description { get; set; } = "";

  /// <summary>The tracker's key once written, e.g. <c>ACME-110</c> or <c>#12</c>.</summary>
  public string? Key { get; set; }

  /// <summary>
  /// Written by an earlier approval for a task the plan no longer has (REQ-034 AC18, ADR-v4w9). It stays in the
  /// tracker as it is; the plan page lists it so a person can close it there.
  /// </summary>
  public bool NoLongerInPlan { get; set; }
}

/// <summary>One task of a plan: small enough for one context window and one commit.</summary>
public class PlanTask
{
  public string Title { get; set; } = "";

  /// <summary>Repository-relative paths the task touches.</summary>
  public List<string> Files { get; set; } = [];

  /// <summary>1-based numbers of the spec's rules the task covers.</summary>
  public List<int> Rules { get; set; } = [];

  /// <summary>The test or check that tells the task is done.</summary>
  public string Check { get; set; } = "";

  public TaskSize Size { get; set; }
}
