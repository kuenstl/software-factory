namespace Factory.Core.Domain;

/// <summary>Where a refinement chat stands (REQ-002; the full flow arrives in milestone 5).</summary>
public enum RefinementState
{
  /// <summary>The agent asks clarifying questions before it writes anything.</summary>
  Grilling,

  /// <summary>Spec, hidden scenarios and sub-tasks are drafted and editable.</summary>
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

  /// <summary>Holdout set: one Gherkin <c>.feature</c> file per rule with hidden examples (REQ-038).</summary>
  public List<FeatureFile> HiddenScenarios { get; set; } = [];

  /// <summary>One <c>.feature</c> file per rule from its visible examples; they go to the agent and to Jira (REQ-038).</summary>
  public List<FeatureFile> VisibleScenarios { get; set; } = [];

  /// <summary>The developer says behaviour must not change (REQ-002 AC22): the hidden scenarios must pass today.</summary>
  public bool Refactoring { get; set; }

  /// <summary>The last run of the hidden scenarios on today's code (REQ-002 AC22, ADR-0050); <c>null</c> until someone checks.</summary>
  public ScenarioCheck? ScenarioCheck { get; set; }

  /// <summary>
  /// The step definitions the factory wrote for the hidden scenarios, and the code seam they call (REQ-qj87, ADR-phw6);
  /// <c>null</c> until the first check against today's code.
  /// </summary>
  public AcceptanceSteps? AcceptanceSteps { get; set; }

  /// <summary>
  /// Repository paths of the former plan step. Only older refinements have them; since
  /// ADR-0048 the Plan station's tasks name the files.
  /// </summary>
  public List<string> ImpactFiles { get; set; } = [];

  /// <summary>Agent-sized sub-tasks.</summary>
  public List<SubTask> SubTasks { get; set; } = [];

  /// <summary>Where the conversation stands (REQ-002 AC7).</summary>
  public RefinementStep Step { get; set; }

  /// <summary>What the user answered so far.</summary>
  public RefinementAnswers Answers { get; set; } = new();

  /// <summary>The proposal the agent made for the current step; prefills the answer box.</summary>
  public string Suggestion { get; set; } = "";

  public string CreatedBy { get; set; } = "";

  public DateTimeOffset CreatedAt { get; set; }

  /// <summary>The Jira comment with the spec, once written; a retried approval does not write it again.</summary>
  public string? SpecCommentId { get; set; }

  public string? ApprovedBy { get; set; }

  public DateTimeOffset? ApprovedAt { get; set; }

  /// <summary>
  /// Who last withdrew the approval (REQ-002 AC36, ADR-r836); <c>null</c> while it never was. The spec comment and a
  /// new feature's issue stay in the tracker, so approving again writes a new comment and creates no second issue.
  /// </summary>
  public string? WithdrawnBy { get; set; }

  public DateTimeOffset? WithdrawnAt { get; set; }

  /// <summary>
  /// A new feature refined without a ticket (REQ-037 AC7): <see cref="TicketKey"/> stays empty until
  /// the approval creates the Jira issue.
  /// </summary>
  public bool NewFeature { get; set; }

  /// <summary>
  /// The name of a new feature, empty until the agent names it (REQ-037 AC14, ADR-0058); the summary of the Jira
  /// issue its approval creates.
  /// </summary>
  public string FeatureSummary { get; set; } = "";

  /// <summary>
  /// What the developer wrote about a new feature when starting it: since ADR-0058 their first message in the chat.
  /// Untrusted like ticket text.
  /// </summary>
  public string FeatureDescription { get; set; } = "";

  /// <summary>
  /// The issue type a new feature's approval creates its issue as, one of the tracker's
  /// <c>FeatureIssueTypes</c>; empty for the tracker's default (REQ-jby9 AC4).
  /// </summary>
  public string FeatureIssueType { get; set; } = "";

  /// <summary>
  /// What lists show for a new feature: its name, or the start of its first message until the agent names it
  /// (REQ-037 AC14). Not stored.
  /// </summary>
  public string FeatureLabel
  {
    get
    {
      if (FeatureSummary.Length > 0)
      {
        return FeatureSummary;
      }

      var line = string.Join(' ', FeatureDescription.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
      return line.Length <= 80 ? line : line[..80].TrimEnd() + "…";
    }
  }

  /// <summary>Extra context for the agent: files, Jira issues, GitHub issues (REQ-037).</summary>
  public List<ContextItem> Context { get; set; } = [];
}

/// <summary>What the agent found in the code before its first question, and what it read it from (REQ-002 AC33).</summary>
public class FirstCodeRead
{
  /// <summary>A hash of the base branch's head, the ticket's text and the context the read saw.</summary>
  public string Key { get; set; } = "";

  public List<string> Existing { get; set; } = [];

  public List<string> Changes { get; set; } = [];
}

/// <summary>Where an item of refinement context comes from (REQ-037 AC1).</summary>
public enum ContextKind
{
  File,
  JiraIssue,
  GitHubIssue,
}

/// <summary>
/// A snapshot of extra context for the refinement agent (REQ-037). Its content is untrusted:
/// it reaches prompts only as delimited data and is never written to Jira.
/// </summary>
public class ContextItem
{
  public ContextKind Kind { get; set; }

  /// <summary>The file name, the Jira key or <c>owner/repo#123</c>; unique per kind within a refinement.</summary>
  public string Reference { get; set; } = "";

  /// <summary>A file's name, an issue's summary or title.</summary>
  public string Title { get; set; } = "";

  public string Content { get; set; } = "";

  /// <summary>The snapshot was cut at the limit.</summary>
  public bool Truncated { get; set; }

  public string AddedBy { get; set; } = "";

  public DateTimeOffset AddedAt { get; set; }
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

/// <summary>The hidden scenarios of a draft run on a clean checkout of the mirror's head (ADR-0050).</summary>
public class ScenarioCheck
{
  /// <summary>The commit the scenarios ran on.</summary>
  public string Commit { get; set; } = "";

  public DateTimeOffset At { get; set; }

  /// <summary>Of the hidden scenarios that ran; a check of other scenarios no longer counts.</summary>
  public string ScenariosHash { get; set; } = "";

  public List<ScenarioCheckOutcome> Outcomes { get; set; } = [];
}

/// <summary>
/// Step definitions the factory wrote for a draft's hidden scenarios (REQ-qj87, ADR-phw6). They grade the run as
/// written and go into the pull request with the feature files.
/// </summary>
public class AcceptanceSteps
{
  /// <summary>Of the hidden scenarios they were written for; written for other scenarios they are written again.</summary>
  public string ScenariosHash { get; set; } = "";

  public DateTimeOffset At { get; set; }

  /// <summary>Repository-relative folder of the Reqnroll test project the hidden features run in.</summary>
  public string Project { get; set; } = "";

  /// <summary>Its folder of step definitions; verification puts it back to the base commit before the generated ones go in.</summary>
  public string Steps { get; set; } = "";

  /// <summary>True when <see cref="Files"/> holds the factory's generated project file, for a repository without Reqnroll.</summary>
  public bool ProjectGenerated { get; set; }

  /// <summary>The step definitions, and the project file when <see cref="ProjectGenerated"/>; paths are repository-relative.</summary>
  public List<GeneratedFile> Files { get; set; } = [];

  /// <summary>Signatures of the new code the steps call, e.g. <c>Thermostat.Boost(TimeOnly at)</c>: the code seam.</summary>
  public List<string> Seam { get; set; } = [];

  /// <summary>Steps the writer could not write a definition for, with its reason.</summary>
  public List<UnwrittenStep> Unwritten { get; set; } = [];

  /// <summary>How often the step writer repaired these steps until they built on today's code (REQ-qj87 AC15).</summary>
  public int Repairs { get; set; }
}

/// <summary>A file the factory wrote for the repository (REQ-qj87).</summary>
public class GeneratedFile
{
  /// <summary>Repository-relative path with forward slashes.</summary>
  public string Path { get; set; } = "";

  public string Content { get; set; } = "";
}

/// <summary>A hidden step the step writer could not define, and why (REQ-qj87 AC5).</summary>
public class UnwrittenStep
{
  public string Step { get; set; } = "";

  public string Reason { get; set; } = "";
}

/// <summary>One hidden scenario on today's code.</summary>
public class ScenarioCheckOutcome
{
  public string Feature { get; set; } = "";

  public string Scenario { get; set; } = "";

  public bool Passed { get; set; }

  /// <summary>False when a step has no binding or nothing built: the scenario checked nothing.</summary>
  public bool Ran { get; set; }

  /// <summary>True when a step has no binding: the scenario can never check anything (ADR-0081).</summary>
  public bool Unbound { get; set; }

  /// <summary>True when the scenarios did not build only because code the seam names is missing (REQ-qj87 AC6).</summary>
  public bool NeedsSeam { get; set; }

  public string Message { get; set; } = "";
}

/// <summary>A Gherkin feature file: of the holdout set, or of the visible scenarios (REQ-038).</summary>
public class FeatureFile
{
  /// <summary>File name, e.g. <c>acme-101-night-mode.feature</c>.</summary>
  public string FileName { get; set; } = "";

  public string Content { get; set; } = "";
}

public class SubTask
{
  public string Summary { get; set; } = "";

  public string Description { get; set; } = "";

  /// <summary>The Jira key once created; an approval that is retried skips it (REQ-002 business rule).</summary>
  public string? JiraKey { get; set; }
}

/// <summary>The steps of a refinement conversation, in order (REQ-002 AC7).</summary>
public enum RefinementStep
{
  Idea,
  Why,
  Rules,
  Examples,

  /// <summary>No longer asked (ADR-0048); a refinement saved here finishes with its next answer.</summary>
  Plan,

  /// <summary>All answers are in; the draft can be edited and approved.</summary>
  Done,
}

/// <summary>The user's answers, step by step.</summary>
public class RefinementAnswers
{
  public string Idea { get; set; } = "";

  public string Why { get; set; } = "";

  public List<RuleAnswer> Rules { get; set; } = [];

  /// <summary>The rule whose examples are being collected in the Examples step.</summary>
  public int RuleIndex { get; set; }

  /// <summary>Every grilling question asked so far: answered ones are decisions, the others open questions (REQ-002 AC16-AC20).</summary>
  public List<Clarification> Clarifications { get; set; } = [];

  /// <summary>The grilling round waiting for the developer's answer; empty when none is open.</summary>
  public List<Clarification> Round { get; set; } = [];

  /// <summary>How many rounds the agent asked in the current step (per rule in the Examples step).</summary>
  public int Rounds { get; set; }

  /// <summary>Why the developer sent drafts back, oldest first (REQ-002 AC21, ADR-0049); every later prompt carries them.</summary>
  public List<string> SentBack { get; set; } = [];

  /// <summary>
  /// What the developer asked to change in the agent's proposal of the current step, oldest first
  /// (REQ-002 AC23, ADR-0053). The agent proposes again with it; a new step starts with none.
  /// </summary>
  public List<string> Feedback { get; set; } = [];

  /// <summary>What the code already does that the ticket touches, from the research before the first question (REQ-002 AC25, ADR-0073).</summary>
  public List<string> Existing { get; set; } = [];

  /// <summary>Roughly what the code still lacks for the ticket (REQ-002 AC25, ADR-0073).</summary>
  public List<string> Changes { get; set; } = [];

  /// <summary>Whether the latest code research failed; the refinement went on with the lists it had (ADR-0073).</summary>
  public bool ResearchFailed { get; set; }

  /// <summary>
  /// The step at which the lists were read: <see cref="RefinementStep.Idea"/> before the first question,
  /// <see cref="RefinementStep.Rules"/> once the idea, the why and their decisions were known; <c>null</c> before any research (ADR-0073).
  /// </summary>
  public RefinementStep? ResearchedAt { get; set; }

  /// <summary>
  /// The read of the code before the first question, kept across starting over so that it can be taken again while
  /// the code, the ticket and the context are as they were (REQ-002 AC33, ADR-gzq6); <c>null</c> until a first read succeeded.
  /// </summary>
  public FirstCodeRead? FirstRead { get; set; }
}

/// <summary>
/// One grilling question with the agent's recommended answer (REQ-002 AC16).
/// An empty <see cref="Answer"/> marks an open question.
/// </summary>
public class Clarification
{
  public RefinementStep Step { get; set; }

  /// <summary>The rule the question is about, in the Examples step.</summary>
  public string? Rule { get; set; }

  /// <summary>A short name, e.g. "Night window".</summary>
  public string Title { get; set; } = "";

  public string Question { get; set; } = "";

  /// <summary>The agent's recommended answer; "yes" accepts it.</summary>
  public string Recommendation { get; set; } = "";

  /// <summary>Up to two other answers the agent offered, each with its consequence (ADR-k2d5); mostly none.</summary>
  public List<ClarificationAlternative> Alternatives { get; set; } = [];

  /// <summary>The developer's answer; empty while the question is open.</summary>
  public string Answer { get; set; } = "";

  public bool IsOpen => Answer.Trim().Length == 0;
}

/// <summary>An answer to a grilling question other than the recommendation, and what it leads to (ADR-k2d5).</summary>
public class ClarificationAlternative
{
  public string Answer { get; set; } = "";

  /// <summary>One line: what this answer leads to.</summary>
  public string Consequence { get; set; } = "";
}

/// <summary>One rule: its name, its EARS sentence and its Given/When/Then examples.</summary>
public class RuleAnswer
{
  public string Name { get; set; } = "";

  /// <summary>The rule as an EARS sentence (REQ-038); empty in refinements drafted before it.</summary>
  public string Requirement { get; set; } = "";

  public List<string> Examples { get; set; } = [];

  /// <summary>Indexes into <see cref="Examples"/> of the examples kept back as hidden scenarios (REQ-038).</summary>
  public List<int> Hidden { get; set; } = [];

  /// <summary>The rule as the planner and the Plan page show it: "name: EARS sentence", or the name alone.</summary>
  public string Display => Requirement.Length > 0 ? $"{Name}: {Requirement}" : Name;
}
