namespace Factory.Core.Domain;

/// <summary>Where a refinement chat stands (REQ-002; the full flow arrives in milestone 5).</summary>
public enum RefinementState
{
  /// <summary>The agent asks clarifying questions before it writes anything.</summary>
  Grilling,

  /// <summary>Spec, hidden scenarios, impact files and sub-tasks are drafted and editable.</summary>
  Drafted,

  /// <summary>A person approved the draft; the ticket can be planned.</summary>
  Approved,
}

/// <summary>
/// One refinement of a ticket: the chat, and the spec it produced. The hidden
/// acceptance scenarios are stored only here, never in a context bundle
/// (QUAL-002).
/// </summary>
public class Refinement
{
  public int Id { get; set; }

  public string TicketKey { get; set; } = "";

  public RefinementState State { get; set; }

  public List<ChatMessage> Messages { get; set; } = [];

  /// <summary>The spec in Markdown, from <c>factory/refinement/spec-template.md</c>.</summary>
  public string Spec { get; set; } = "";

  /// <summary>Holdout set: one Gherkin <c>.feature</c> file per rule.</summary>
  public List<HiddenScenario> HiddenScenarios { get; set; } = [];

  /// <summary>Repository paths suggested by the impact analysis.</summary>
  public List<string> ImpactFiles { get; set; } = [];

  /// <summary>Agent-sized sub-tasks.</summary>
  public List<SubTask> SubTasks { get; set; } = [];

  public string CreatedBy { get; set; } = "";

  public DateTimeOffset CreatedAt { get; set; }

  public string? ApprovedBy { get; set; }

  public DateTimeOffset? ApprovedAt { get; set; }
}

/// <summary>Who wrote a chat message.</summary>
public enum ChatAuthor
{
  Agent,
  User,
}

public class ChatMessage
{
  public ChatAuthor From { get; set; }

  public string Text { get; set; } = "";

  public DateTimeOffset At { get; set; }
}

/// <summary>A Gherkin feature file of the holdout set.</summary>
public class HiddenScenario
{
  /// <summary>File name, e.g. <c>acme-101-night-mode.feature</c>.</summary>
  public string FileName { get; set; } = "";

  public string Content { get; set; } = "";
}

public class SubTask
{
  public string Summary { get; set; } = "";

  public string Description { get; set; } = "";
}
