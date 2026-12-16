using Factory.Core.Audit;
using Factory.Core.Bundles;
using Factory.Core.Configuration;
using Factory.Core.Domain;
using Factory.Core.Health;
using Factory.Core.Planning;
using Factory.Core.Refinement;
using Factory.Core.Runs;
using Factory.Web.Hosting;

namespace Factory.Web.Api;

// The JSON shapes of the factory's API (REQ-019). Records only: no EF entity leaves the server,
// so a new column never reaches a client by accident. Enums are written as their names.

/// <summary>Who is signed in, and in which mode the factory runs.</summary>
/// <param name="IssueTracker">Where the tickets live, <c>Jira</c> or <c>GitHubIssues</c>, so the UI names it (REQ-039 AC10).</param>
public sealed record MeDto(string User, string Mode, string IssueTracker = "Jira");

/// <summary>The "Needs you" overview (REQ-016).</summary>
public sealed record OverviewDto(IReadOnlyList<AttentionDto> Items, IReadOnlyList<StageCountDto> Stages, IReadOnlyList<TicketRowDto> Tickets);

/// <summary>One thing that waits for a person; <see cref="Page"/> is the UI route that clears it.</summary>
public sealed record AttentionDto(AttentionKind Kind, int? Stage, string StageNumeral, string Subject, string Detail, string Action, string? TicketKey, int? RunId, string Page)
{
  public static AttentionDto From(AttentionItem item) => new(
    item.Kind, (int?)item.Stage, item.Stage is { } s ? Attention.Label(s).Numeral : "!",
    item.Subject, item.Detail, item.Action, item.TicketKey, item.RunId, AttentionSource.PageOf(item));
}

/// <summary>Open items of one stage, as the navigation shows them (REQ-016 AC4).</summary>
public sealed record StageCountDto(int Stage, string Numeral, string Name, int Count);

/// <summary>A ticket row of the overview and the refinement list.</summary>
public sealed record TicketRowDto(string Key, string Summary, string JiraStatus, RefinementState? Refinement, int Criteria)
{
  public static TicketRowDto From(TicketWithRefinement row) =>
    new(row.Ticket.Key, row.Ticket.Summary, row.Ticket.Status, row.State, row.Ticket.AcceptanceCriteria.Count);
}

/// <summary>A ticket as Jira describes it. Its text is untrusted: clients show it as text only (QUAL-004).</summary>
/// <param name="Url">The issue's page in Jira or on GitHub (REQ-002 AC28); <c>null</c> in demo mode and before the issue exists.</param>
public sealed record TicketDto(string Key, string Summary, string Description, IReadOnlyList<string> AcceptanceCriteria, string JiraStatus, string IssueType = "", string? Url = null)
{
  public static TicketDto From(Ticket ticket) => From(ticket, IssueLinks.None);

  public static TicketDto From(Ticket ticket, IssueLinks links) =>
    new(ticket.Key, ticket.Summary, ticket.Description, ticket.AcceptanceCriteria, ticket.Status, ticket.IssueType, links.For(ticket.Key)?.AbsoluteUri);
}

/// <summary>The refinement page: the ticket and its latest refinement, if one was started.</summary>
/// <param name="FeatureIssueTypes">The issue types a new feature can be created as, the default first (REQ-jby9 AC4); empty for a ticket and for a tracker without types.</param>
public sealed record RefinementViewDto(TicketDto Ticket, RefinementDto? Refinement, IReadOnlyList<string>? FeatureIssueTypes = null);

/// <summary>A refinement with what the page needs to show and edit it (REQ-002).</summary>
/// <param name="FeatureName">A new feature's name, empty until the agent names it (REQ-037 AC14); empty for a ticket.</param>
/// <param name="FeatureIssueType">The issue type a new feature is created as; empty for the tracker's default (REQ-jby9 AC4).</param>
/// <param name="Checking">The check against today's code in progress (REQ-002 AC35), or <c>null</c>.</param>
/// <param name="CheckFailure">Why the last check failed, until the next check starts (AC35).</param>
/// <param name="AutoCheck">The factory checks the draft on its own (AC35, ADR-mj3n).</param>
/// <param name="HiddenScenariosOn">Drafts keep examples back as hidden scenarios (<c>Factory:Scenarios:Hidden</c>, REQ-038 AC10).</param>
/// <param name="WithdrawnBy">Who last withdrew the spec's approval (REQ-002 AC36, ADR-r836); the spec comment and a new feature's issue stay in the tracker.</param>
public sealed record RefinementDto(
  int Id,
  string TicketKey,
  RefinementState State,
  RefinementStep Step,
  string? CurrentRule,
  IReadOnlyList<ChatMessageDto> Messages,
  string Suggestion,
  string Spec,
  IReadOnlyList<SubTaskDto> SubTasks,
  IReadOnlyList<FeatureFileDto> HiddenScenarios,
  IReadOnlyList<FeatureFileDto> VisibleScenarios,
  IReadOnlyList<RuleDto> Rules,
  IReadOnlyList<ReadyCheckDto> DefinitionOfReady,
  string? ApprovedBy,
  DateTimeOffset? ApprovedAt,
  IReadOnlyList<ClarificationDto> Round,
  IReadOnlyList<ClarificationDto> Clarifications,
  bool NewFeature,
  IReadOnlyList<ContextItemDto> Context,
  bool Refactoring,
  ScenarioCheckDto? ScenarioCheck,
  string FeatureName,
  string Idea,
  string Why,
  CodeResearchDto CodeResearch,
  AcceptanceStepsDto? AcceptanceSteps,
  string FeatureIssueType,
  ScenarioCheckRunDto? Checking = null,
  string? CheckFailure = null,
  bool AutoCheck = false,
  bool HiddenScenariosOn = true,
  string? WithdrawnBy = null,
  DateTimeOffset? WithdrawnAt = null)
{
  public static RefinementDto From(Refinement r) => new(
    r.Id, r.TicketKey, r.State, r.Step, RefinementConversation.CurrentRule(r),
    r.Messages.Select(m => new ChatMessageDto(m.From, m.Text, m.At)).ToList(),
    r.Suggestion, r.Spec,
    r.SubTasks.Select(s => new SubTaskDto(s.Summary, s.Description, s.JiraKey)).ToList(),
    r.HiddenScenarios.Select(h => new FeatureFileDto(h.FileName, h.Content)).ToList(),
    r.VisibleScenarios.Select(v => new FeatureFileDto(v.FileName, v.Content)).ToList(),
    r.Answers.Rules.Select(RuleDto.From).ToList(),
    RefinementDraft.DefinitionOfReady(r).Select(c => new ReadyCheckDto(c.Label, c.Met)).ToList(),
    r.ApprovedBy, r.ApprovedAt,
    r.Answers.Round.Select((c, i) => ClarificationDto.From(c, i)).ToList(),
    r.Answers.Clarifications.Select((c, i) => ClarificationDto.From(c, i)).ToList(),
    r.NewFeature,
    r.Context.Select(ContextItemDto.From).ToList(),
    r.Refactoring,
    ScenarioCheckDto.From(r),
    r.NewFeature ? r.FeatureSummary : "",
    r.Answers.Idea,
    r.Answers.Why,
    new CodeResearchDto(r.Answers.Existing, r.Answers.Changes, r.Answers.ResearchFailed, r.Answers.ResearchedAt),
    AcceptanceStepsDto.From(r),
    r.NewFeature ? r.FeatureIssueType : "",
    WithdrawnBy: r.WithdrawnBy,
    WithdrawnAt: r.WithdrawnAt);
}

/// <summary>The step definitions the factory wrote for the draft's scenarios (REQ-qj87 AC5).</summary>
/// <param name="Current">False when the hidden scenarios changed since they were written: the next check writes them again.</param>
/// <param name="Project">The test project they run in.</param>
/// <param name="ProjectGenerated">True when the factory generates that project; its file is among <paramref name="Files"/>.</param>
public sealed record AcceptanceStepsDto(DateTimeOffset At, bool Current, string Project, bool ProjectGenerated, IReadOnlyList<FeatureFileDto> Files, IReadOnlyList<string> Seam, IReadOnlyList<UnwrittenStepDto> Unwritten, int Repairs)
{
  public static AcceptanceStepsDto? From(Refinement r) => r.AcceptanceSteps is { } s
    ? new(s.At, AcceptanceSuites.Current(r) is not null, s.Project, s.ProjectGenerated, s.Files.Select(f => new FeatureFileDto(f.Path, f.Content)).ToList(), s.Seam.ToList(),
      s.Unwritten.Select(u => new UnwrittenStepDto(u.Step, u.Reason)).ToList(), s.Repairs)
    : null;
}

public sealed record UnwrittenStepDto(string Step, string Reason);

/// <summary>What the agent found in the code before its first question (REQ-002 AC25, ADR-0073).</summary>
/// <param name="Failed">The latest read failed; the refinement went on with the lists of the read before, if any.</param>
/// <param name="ReadAt">Idea: before the first question; Rules: once the idea and the why were known; null before any read.</param>
public sealed record CodeResearchDto(IReadOnlyList<string> Existing, IReadOnlyList<string> Changes, bool Failed, RefinementStep? ReadAt);

/// <summary>The draft's hidden scenarios on today's code (REQ-002 AC22, ADR-0050).</summary>
/// <param name="Current">False when the hidden scenarios changed since the check: it no longer counts.</param>
public sealed record ScenarioCheckDto(string Commit, DateTimeOffset At, bool Current, IReadOnlyList<ScenarioCheckOutcomeDto> Outcomes)
{
  public static ScenarioCheckDto? From(Refinement r) => r.ScenarioCheck is { } c
    ? new(c.Commit, c.At, ScenarioChecks.Current(r) is not null, c.Outcomes.Select(o => new ScenarioCheckOutcomeDto(o.Feature, o.Scenario, o.Unbound ? "unbound" : o.NeedsSeam ? "needs-seam" : !o.Ran ? "not-run" : o.Passed ? "passes" : "fails", o.Message)).ToList())
    : null;
}

/// <summary>A check against today's code in progress (REQ-002 AC35): its step, when and by whom it started.</summary>
/// <param name="Step"><c>Waiting</c>, <c>Steps</c> (step 1 of 2) or <c>Scenarios</c> (step 2 of 2).</param>
/// <param name="Automatic">The factory started it on its own.</param>
/// <param name="Commit">The commit it runs on, once known.</param>
public sealed record ScenarioCheckRunDto(ScenarioCheckStep Step, DateTimeOffset StartedAt, string StartedBy, bool Automatic, string? Commit)
{
  public static ScenarioCheckRunDto? From(ScenarioCheckRunState? state) =>
    state is null ? null : new(state.Step, state.StartedAt, state.StartedBy, state.Automatic, state.Commit);
}

/// <param name="Result">fails, unbound, needs-seam (REQ-qj87 AC6), not-run or passes.</param>
public sealed record ScenarioCheckOutcomeDto(string Feature, string Scenario, string Result, string Message);

/// <summary>An item of refinement context (REQ-037), without its content: the agent reads that, the page needs only its size.</summary>
public sealed record ContextItemDto(ContextKind Kind, string Reference, string Label, string Title, int Characters, bool Truncated, string AddedBy, DateTimeOffset AddedAt)
{
  public static ContextItemDto From(ContextItem c) =>
    new(c.Kind, c.Reference, RefinementContext.Label(c), c.Title, c.Content.Length, c.Truncated, c.AddedBy, c.AddedAt);
}

/// <summary>
/// Adds context: a Jira key or a GitHub issue as <see cref="Reference"/>, or a file's name with its
/// text as <see cref="Content"/>, or a PDF or Word file's bytes in base64 as <see cref="Data"/> (REQ-037 AC11).
/// </summary>
public sealed record AddContextRequest(ContextKind Kind, string Reference, string? Content, string? Data = null);

/// <summary>Starts a new feature with the developer's first message in the chat (REQ-037 AC7, ADR-0058).</summary>
public sealed record NewFeatureRequest(string Idea);

/// <summary>A new feature that is not approved yet, as the Refine page lists it.</summary>
public sealed record NewFeatureRowDto(int Id, string Summary, RefinementState State)
{
  public static NewFeatureRowDto From(Refinement r) => new(r.Id, r.FeatureLabel, r.State);
}

/// <summary>
/// A grilling question (REQ-002 AC16-AC20). <see cref="Index"/> addresses it when an open
/// question is answered in the draft; an empty <see cref="Answer"/> marks it open.
/// </summary>
/// <param name="Alternatives">Up to two other answers, each with its consequence; mostly none (ADR-k2d5).</param>
public sealed record ClarificationDto(int Index, RefinementStep Step, string? Rule, string Title, string Question, string Recommendation, string Answer, IReadOnlyList<AlternativeDto> Alternatives)
{
  public static ClarificationDto From(Clarification c, int index) =>
    new(index, c.Step, c.Rule, c.Title, c.Question, c.Recommendation, c.Answer, c.Alternatives.Select(a => new AlternativeDto(a.Answer, a.Consequence)).ToList());
}

/// <summary>An answer to a grilling question other than the recommendation, and what it leads to (ADR-k2d5).</summary>
public sealed record AlternativeDto(string Answer, string Consequence);

/// <summary>The answer to an open question in the draft.</summary>
public sealed record OpenQuestionAnswer(string? Answer);

public sealed record ChatMessageDto(ChatAuthor From, string Text, DateTimeOffset At);

public sealed record SubTaskDto(string Summary, string Description, string? JiraKey);

/// <summary>
/// A feature file (REQ-038): a visible one, or a hidden one, which is shown to the signed-in user
/// only and never sent to Jira or an agent (QUAL-002).
/// </summary>
public sealed record FeatureFileDto(string FileName, string Content);

/// <summary>A rule as the draft shows it (REQ-038): its EARS sentence and pattern, and its examples.</summary>
/// <param name="Pattern">The EARS pattern as people say it, e.g. "event-driven"; <c>null</c> when the rule is not EARS.</param>
public sealed record RuleDto(string Name, string Requirement, string? Pattern, IReadOnlyList<ExampleDto> Examples)
{
  public static RuleDto From(RuleAnswer rule) => new(
    rule.Name, rule.Requirement,
    EarsRequirement.Parse(rule.Requirement) is { } ears ? EarsRequirement.Label(ears.Pattern) : null,
    rule.Examples.Select((e, i) => new ExampleDto(e, rule.Hidden.Contains(i))).ToList());
}

/// <summary>A Given/When/Then example and whether it is kept back as a hidden scenario.</summary>
public sealed record ExampleDto(string Text, bool Hidden);

/// <summary>Hides or shows an example of the draft (REQ-038 AC4).</summary>
public sealed record HideExampleRequest(bool Hidden);

public sealed record ReadyCheckDto(string Label, bool Met);

/// <summary>
/// An answer in the refinement chat, with the files attached to it in the answer box (REQ-037 AC1,
/// ADR-0074); they join the context when the answer is taken.
/// </summary>
public sealed record ReplyRequest(string Answer, IReadOnlyList<ReplyFile>? Files = null);

/// <summary>
/// A file attached to an answer: its name with its text as <see cref="Content"/>, or a PDF or Word
/// file's bytes in base64 as <see cref="Data"/> (REQ-037 AC11).
/// </summary>
public sealed record ReplyFile(string Name, string? Content, string? Data = null);

/// <summary>Text that names Jira or GitHub issues to add as context (REQ-037 AC12).</summary>
public sealed record NamedContextRequest(string? Text);

/// <summary>Sends a draft back with a reason (REQ-002 AC21).</summary>
public sealed record SendBackRequest(string? Reason);

/// <summary>The refinement after an answer; <see cref="Problem"/> says why an answer was refused.</summary>
public sealed record ReplyResponse(RefinementDto Refinement, bool Accepted, string? Problem);

/// <summary>The edited draft. Sub-tasks stay one per rule (REQ-002).</summary>
/// <param name="Refactoring">Behaviour must not change (REQ-002 AC22); <c>null</c> keeps it.</param>
/// <param name="Name">A new feature's name (REQ-037 AC14); <c>null</c> keeps it.</param>
/// <param name="IssueType">A new feature's issue type (REQ-jby9 AC4); null keeps it, empty is the default.</param>
public sealed record DraftRequest(string Spec, IReadOnlyList<SubTaskDraft> SubTasks, bool? Refactoring = null, string? Name = null, string? IssueType = null);

public sealed record SubTaskDraft(string Summary, string Description);

/// <summary>Everything the page that starts runs offers (REQ-003): tickets with an approved plan, run types, executors.</summary>
public sealed record PlannerDto(
  DateOnly Night,
  BudgetDto Budget,
  IReadOnlyList<RunTypeDto> RunTypes,
  IReadOnlyList<string> Executors,
  IReadOnlyList<TicketDto> ApprovedPlans,
  IReadOnlyList<RunDto> Runs);

public sealed record BudgetDto(int Runs, int MaxRuns, long Tokens)
{
  public static BudgetDto From(NightBudget budget) => new(budget.Runs, budget.MaxRuns, budget.Tokens);
}

/// <param name="Autonomy">As written in <c>run-types.yaml</c>; <c>report</c> runs start with a button (REQ-003 AC10).</param>
public sealed record RunTypeDto(string Name, string Description, string DefaultPromptVersion, IReadOnlyList<string> PromptVersions, string Autonomy = "pull-request")
{
  public static RunTypeDto From(RunTypeConfig runType) =>
    new(runType.Name, runType.Description, runType.DefaultPromptVersion, runType.PromptTemplates.Keys.ToList(), RunTypeConfig.AutonomyName(runType.Autonomy));
}

/// <summary>A planned or finished run, without its result.</summary>
/// <param name="FixOfRunId">For a review fix run: the run whose pull request it fixes (REQ-nj7d AC7); <c>null</c> for every other run.</param>
public sealed record RunDto(int Id, string TicketKey, string RunType, string PromptVersion, string Executor, RunStatus Status, bool StartsNow, bool AbTest, int? FixOfRunId = null)
{
  public static RunDto From(Run run) =>
    new(run.Id, run.TicketKey, run.RunType, run.PromptVersion, run.Executor, run.Status, run.NotBefore is null, run.ExperimentGroup is not null, run.FixOfRunId);
}

/// <summary>New runs; they start now and the server picks the night they count toward (ADR-0040).</summary>
/// <param name="Executor">Left out by the Prompt lab: the runs use the first configured executor (REQ-003 AC2).</param>
public sealed record PlanRunsRequest(IReadOnlyList<string> TicketKeys, string RunType, IReadOnlyList<string> PromptVersions, string? Executor = null);

public sealed record PlanRunsResponse(bool Accepted, IReadOnlyList<string> Problems, IReadOnlyList<RunDto> Runs);

/// <summary>The latest runs, newest first: the Implementation page (REQ-006).</summary>
/// <param name="Limit">How many runs one page of the list holds.</param>
/// <param name="Older">The <c>from</c> that adds the next page of older runs (REQ-006 AC1); <c>null</c> when there are none.</param>
public sealed record RunListDto(IReadOnlyList<ReportRowDto> Rows, int Limit, int? Older)
{
  public static RunListDto From(RunListData report) => new(report.Rows.Select(ReportRowDto.From).ToList(), RunList.Latest, report.Older);
}

/// <summary>
/// The factory's metrics (REQ-035). Durations are formatted like the station times
/// (<see cref="StationTimes.Format"/>); rates are a count and its base.
/// </summary>
public sealed record MetricsDto(
  int EndedRuns,
  LeadTimeDto LeadTime,
  AutonomyDto Autonomy,
  CostDto Cost,
  IReadOnlyList<GateDto> Gates,
  RatioDto Noise,
  IReadOnlyList<ExperimentDto> Experiments,
  IReadOnlyList<ScanFindingDto> Findings,
  IReadOnlyList<SuggestionDto> Suggestions,
  RatioDto CommentsActedOn)
{
  public static MetricsDto From(MetricsData metrics) => new(
    metrics.EndedRuns,
    LeadTimeDto.From(metrics.LeadTime),
    new AutonomyDto(
      RatioDto.From(metrics.Autonomy.WithoutHelp),
      RatioDto.From(metrics.Autonomy.ScenariosPassed),
      RatioDto.From(metrics.Autonomy.Rejected),
      metrics.Autonomy.Causes.Select(c => new CauseCountDto(FailureCategories.Name(c.Category), c.Runs)).ToList()),
    new CostDto(metrics.Cost.Tokens, metrics.Cost.MedianPerRun, metrics.Cost.PullRequests, metrics.Cost.PerPullRequest, RatioDto.From(metrics.Cost.OverBudget)),
    metrics.Gates.Select(g => new GateDto(g.Name, g.Station, RatioDto.From(g.Passed))).ToList(),
    RatioDto.From(metrics.Noise),
    metrics.Experiments.Select(e => new ExperimentDto(e.Group, e.TicketKey, e.Runs.Select(ReportRowDto.From).ToList(), e.Better?.Run.Id, e.Waiting)).ToList(),
    metrics.Findings.Select(f => new ScanFindingDto(f.TicketKey, f.RunId, f.RunType, f.Text)).ToList(),
    metrics.Suggestions.Select(s => new SuggestionDto(s.TicketKey, s.RunId, s.Question, s.Target)).ToList(),
    RatioDto.From(metrics.CommentsActedOn));
}

/// <summary>A rate as a count and its base (REQ-035 AC7); a base of 0 means there is nothing to rate.</summary>
public sealed record RatioDto(int Count, int Of)
{
  public static RatioDto From(Ratio ratio) => new(ratio.Count, ratio.Of);
}

/// <param name="MedianLead">The median lead time, e.g. "3 h 20 min"; <c>null</c> without a finished flow.</param>
/// <param name="FlowEfficiency">Work ÷ lead time in whole percent; <c>null</c> without lead time.</param>
/// <param name="MedianReview">The median time from a finished run to its AI review; <c>null</c> without a review.</param>
public sealed record LeadTimeDto(int Runs, string? MedianLead, int? FlowEfficiency, string Work, string Lead, int ReviewedRuns, string? MedianReview, RatioDto Rework)
{
  public static LeadTimeDto From(LeadTimeMetrics m) => new(
    m.Runs,
    m.MedianLead is { } lead ? StationTimes.Format(lead) : null,
    m.FlowEfficiency is { } share ? (int)Math.Round(share * 100) : null,
    StationTimes.Format(m.Work),
    StationTimes.Format(m.Lead),
    m.ReviewedRuns,
    m.MedianReview is { } review ? StationTimes.Format(review) : null,
    RatioDto.From(m.Rework));
}

/// <param name="Causes">Runs per cause category, by the category's name such as "missing tests".</param>
public sealed record AutonomyDto(RatioDto WithoutHelp, RatioDto ScenariosPassed, RatioDto Rejected, IReadOnlyList<CauseCountDto> Causes);

public sealed record CauseCountDto(string Category, int Runs);

/// <param name="MedianPerRun">The median tokens per ended run; <c>null</c> without a result.</param>
/// <param name="PerPullRequest">All tokens ÷ runs that opened a pull request; <c>null</c> without a pull request.</param>
public sealed record CostDto(long Tokens, long? MedianPerRun, int PullRequests, long? PerPullRequest, RatioDto OverBudget);

/// <summary>The pass rate of one gate at the station it guards (REQ-035 AC5).</summary>
public sealed record GateDto(string Name, Station Station, RatioDto Passed);

/// <summary>A finding of a report-level run such as the tech-debt scan (REQ-025).</summary>
public sealed record ScanFindingDto(string TicketKey, int RunId, string RunType, string Text);

/// <summary>
/// Time per station (REQ-023). Durations are formatted as the Blazor page shows them
/// (<see cref="StationTimes.Format"/>), so both UIs read the same text.
/// </summary>
public sealed record StationReportDto(IReadOnlyList<Station> StationOrder, IReadOnlyList<StationSummaryDto> Stations, Station? Bottleneck, IReadOnlyList<TicketFlowDto> Flows)
{
  public static StationReportDto From(StationReport report) => new(
    Enum.GetValues<Station>(),
    report.Stations.Select(s => new StationSummaryDto(s.Station, s.Runs, StationTimes.Format(s.MedianWait), StationTimes.Format(s.MedianWork), StationTimes.Format(s.MedianLead))).ToList(),
    report.Bottleneck,
    report.Flows.Select(f => new TicketFlowDto(
      f.RunId, f.TicketKey, f.RunType, StationTimes.Format(f.Lead),
      f.Stations.Select(s => new StationSpanDto(s.Station, StationTimes.Format(s.Wait), StationTimes.Format(s.Work), StationTimes.Format(s.Lead))).ToList())).ToList());
}

/// <summary>One station over all finished runs (REQ-023).</summary>
public sealed record StationSummaryDto(Station Station, int Runs, string MedianWait, string MedianWork, string MedianLead);

/// <summary>One run's way through the stations (REQ-023).</summary>
public sealed record TicketFlowDto(int RunId, string TicketKey, string RunType, string Lead, IReadOnlyList<StationSpanDto> Stations);

/// <summary>The time one run spent at one station (REQ-023).</summary>
public sealed record StationSpanDto(Station Station, string Wait, string Work, string Lead);

/// <summary>One run with its result, if it has one (REQ-006).</summary>
/// <param name="StopReason">How the run stopped (REQ-006 AC3); <c>null</c> while it is planned or running.</param>
/// <param name="Steps">Steps the agent took; <c>null</c> without a result.</param>
/// <param name="Duration">How long the executor ran, e.g. "7 min"; <c>null</c> without a result.</param>
/// <param name="TokenBudget">The run type's token limit as <c>factory/</c> sets it now; <c>null</c> without one.</param>
/// <param name="UnplannedFiles">Files the patch changed that the approved plan does not list (REQ-006 AC8).</param>
/// <param name="ChangedLines">The diff size: lines the patch adds and removes (REQ-035 AC6); <c>null</c> without a result.</param>
/// <param name="MutantsKilled">Mutants of the changed code the tests killed (REQ-bgg8 AC5); <c>null</c> when mutation testing did not run.</param>
/// <param name="MutantsCounted">Mutants that count for the score; <c>null</c> when mutation testing did not run.</param>
/// <param name="MutationFlag">Why the mutation score flags the run (REQ-bgg8 AC6); <c>null</c> when it does not.</param>
public sealed record ReportRowDto(
  RunDto Run,
  string? FailureCategory,
  int? ScenariosPassed,
  int? ScenariosTotal,
  bool Verified,
  int TestsPassed,
  int TestsFailed,
  long? Tokens,
  int? PullRequestId,
  string? Branch,
  IReadOnlyList<string> GuardFindings,
  IReadOnlyList<string> ScenarioFailures,
  string? StopReason,
  int? Steps,
  string? Duration,
  int? TokenBudget,
  IReadOnlyList<string> UnplannedFiles,
  int? ChangedLines,
  int? MutantsKilled = null,
  int? MutantsCounted = null,
  string? MutationFlag = null)
{
  public static ReportRowDto From(ReportRow row) => new(
    RunDto.From(row.Run),
    row.Category is { } c ? FailureCategories.Name(c) : null,
    row.Result?.ScenariosPassed, row.Result?.ScenariosTotal,
    row.Result?.Verified ?? false, row.Result?.TestsPassed ?? 0, row.Result?.TestsFailed ?? 0,
    row.Tokens,
    row.Result?.PullRequestId, row.Result?.Branch,
    row.Result?.GuardFindings ?? [], row.Result?.ScenarioFailures ?? [],
    row.StopReason, row.Result?.StepsTaken.Count,
    row.Result is { } result ? StationTimes.Format(result.Duration) : null,
    row.TokenBudget,
    row.Result?.UnplannedFiles ?? [],
    row.ChangedLines,
    row.Result?.MutantsKilled,
    row.Result?.MutantsCounted,
    row.Result?.MutationFlag);
}

/// <summary>One run: its row of the Implementation page and what it did and why it stopped (REQ-006 AC9).</summary>
/// <param name="Ended">False while the run is planned or running: it has no result yet.</param>
/// <param name="Summary">The run report's summary, with the factory's reason when the run failed (REQ-006 AC10).</param>
/// <param name="TestOutput">The end of the test command's output; the verification's when it ran.</param>
/// <param name="Trajectory">The last lines of the agent's trajectory (JSON lines), as text.</param>
/// <param name="TrajectoryLines">How many lines the stored trajectory holds.</param>
/// <param name="Mutation">Mutation testing in words (REQ-bgg8 AC5): "10 of 12 mutants killed (83%)" or "not run: …"; <c>null</c> for a run type without it.</param>
/// <param name="Survivors">The surviving mutants by file, line and mutator; empty when none survived or it did not run.</param>
/// <param name="Progress">While the run runs: what it is doing now (REQ-006 AC11); <c>null</c> once it ended, while it is planned, or when this backend does not follow it.</param>
/// <param name="Waits">While the run is planned: why it waits for a run that changes the same files (REQ-bzw6 AC6); <c>null</c> otherwise.</param>
/// <param name="ReportUnread">The run failed, was rejected or cancelled, or is blocked, and nobody marked its report as read (REQ-016 AC7).</param>
/// <param name="CriticRounds">The critic rounds before the pull request (REQ-mj26 AC10); empty when the run had none.</param>
/// <param name="Escalations">What the critic rounds left to a person, and why (REQ-mj26 AC10).</param>
public sealed record RunDetailDto(
  ReportRowDto Row,
  bool Ended,
  string Summary,
  IReadOnlyList<string> StepsTaken,
  IReadOnlyList<string> OpenQuestions,
  string TestCommand,
  string TestOutput,
  string Patch,
  string? Model,
  string BaseCommit,
  IReadOnlyList<string> Trajectory,
  int TrajectoryLines,
  RunProgressDto? Progress,
  string? Mutation,
  IReadOnlyList<string> Survivors,
  string? Waits = null,
  bool ReportUnread = false,
  IReadOnlyList<CriticRoundDto>? CriticRounds = null,
  IReadOnlyList<EscalationDto>? Escalations = null,
  EvidenceDto? Evidence = null)
{
  public static RunDetailDto From(ReportRow row, (IReadOnlyList<string> Lines, int Total) trajectory, RunProgressState? progress = null, string? waits = null)
  {
    var result = row.Result;
    return new(
      ReportRowDto.From(row),
      result is not null,
      result?.Summary ?? "",
      result?.StepsTaken ?? [],
      result?.OpenQuestions ?? [],
      result?.TestCommand ?? "",
      result?.TestOutput ?? "",
      result?.Patch ?? "",
      result?.Model,
      result?.BaseCommit ?? "",
      trajectory.Lines,
      trajectory.Total,
      result is null && progress is not null ? RunProgressDto.From(progress) : null,
      result is null ? null : NightRunner.MutationLine(result),
      result is { MutantsCounted: not null, MutationSummary.Length: > 0 } ? result.MutationSummary.Split('\n') : [],
      row.Run.Status == RunStatus.Planned ? waits : null,
      Attention.ReportUnread(row.Run),
      (result?.CriticRounds ?? []).Select(CriticRoundDto.From).ToList(),
      (result?.Escalations ?? []).Select(EscalationDto.From).ToList(),
      EvidenceDto.From(row.Run));
  }
}

/// <summary>A run's evidence bundle as its page shows it (REQ-j3p3 AC6, AC11).</summary>
/// <param name="State">
/// <c>Written</c>; <c>Pending</c> while the run has not ended; <c>Refused</c> when it was not stored (AC4); <c>Before</c> for a
/// run that ended before evidence bundles existed.
/// </param>
/// <param name="Missing">The files the run did not produce, as "path: reason" (AC3).</param>
public sealed record EvidenceDto(string State, string? Sha256, DateTimeOffset? WrittenAt, long? Size, IReadOnlyList<string> Missing, string? Refusal, DateTimeOffset? RemovedAt = null)
{
  public static EvidenceDto From(Run run) => run switch
  {
    // REQ-h8t7 AC4: the files are gone; the recorded hash stays, for a copy someone downloaded.
    { DataRemovedAt: { } removed } => new("Removed", run.EvidenceSha256, run.EvidenceWrittenAt, null, [], null, removed),
    { EvidenceSha256: { } sha } => new("Written", sha, run.EvidenceWrittenAt, run.EvidenceSize, run.EvidenceMissing, null),
    { EvidenceRefusal: { } refusal } => new("Refused", null, null, null, [], refusal),
    { Status: RunStatus.Planned or RunStatus.Running } => new("Pending", null, null, null, [], null),
    _ => new("Before", null, null, null, [], null),
  };
}

/// <summary>The result of checking a run's evidence bundle (REQ-j3p3 AC7).</summary>
/// <param name="Mismatches">What no longer matches; empty when intact.</param>
public sealed record EvidenceCheckDto(bool Intact, IReadOnlyList<string> Mismatches, DateTimeOffset CheckedAt);

/// <summary>A run's evidence bundle as the review board names it (REQ-j3p3 AC12).</summary>
/// <param name="ShortSha256">The first 12 characters of its SHA-256.</param>
public sealed record BoardEvidenceDto(int RunId, bool FixRun, string ShortSha256)
{
  public const int ShortLength = 12;

  /// <summary>The run that opened the pull request, then each review fix run that pushed, when they have a bundle.</summary>
  public static IReadOnlyList<BoardEvidenceDto> Of(BoardEntry entry) =>
    (entry.Run is { } opener ? [(opener, false)] : Array.Empty<(Run, bool)>())
      .Concat(entry.FixRunsOrNone.Where(r => r.Status == RunStatus.Succeeded).Select(r => (r, true)))
      .Where(p => p.Item1.EvidenceSha256 is { Length: >= ShortLength } && p.Item1.DataRemovedAt is null)
      .Select(p => new BoardEvidenceDto(p.Item1.Id, p.Item2, p.Item1.EvidenceSha256![..ShortLength]))
      .ToList();
}

/// <summary>What a running run is doing (REQ-006 AC11); the trajectory is text, like a finished run's.</summary>
/// <param name="Tokens">The tokens used so far; <c>null</c> while the executor reported none (a build agent reports them at the end).</param>
public sealed record RunProgressDto(string Phase, DateTimeOffset PhaseStartedAt, DateTimeOffset StartedAt, long? Tokens, IReadOnlyList<string> Trajectory, int TrajectoryLines)
{
  public static RunProgressDto From(RunProgressState state) =>
    new(state.Phase, state.PhaseStartedAt, state.StartedAt, state.Tokens, state.Trajectory, state.TrajectoryLines);
}

/// <summary>The runs of one experiment group side by side (REQ-035 AC6).</summary>
/// <param name="Better">The id of the better run; <c>null</c> while a run has not ended or when no run could be scored.</param>
/// <param name="Waiting">Runs of the group that have not ended yet (REQ-035 AC6).</param>
public sealed record ExperimentDto(string Group, string TicketKey, IReadOnlyList<ReportRowDto> Runs, int? Better, int Waiting);

public sealed record SuggestionDto(string TicketKey, int RunId, string Question, string Target);

/// <summary>An open factory pull request on the review board (REQ-007).</summary>
/// <param name="TicketKey">The ticket of the run that opened it, so the board groups the runs of one ticket (REQ-026 AC10); <c>null</c> when the run is not known.</param>
/// <param name="PromptVersion">That run's prompt version, such as <c>v1</c>; <c>null</c> when the run is not known.</param>
/// <param name="Night">The night of that run; <c>null</c> when the run is not known.</param>
/// <param name="ChangeNotes">The agent's reasons per file (REQ-4gb8 AC6): of the run that opened it, then of each review fix run that pushed.</param>
/// <param name="Fix">The review fix of the pull request (REQ-nj7d AC8); <c>null</c> when the configuration offers none.</param>
/// <param name="Evidence">The evidence bundles of its runs (REQ-j3p3 AC12).</param>
public sealed record BoardEntryDto(int PullRequestId, string Title, string FromBranch, string ToBranch, ReviewDto? Review, IReadOnlyList<FindingDto> Findings, string? TicketKey = null, string? PromptVersion = null, DateOnly? Night = null, IReadOnlyList<ChangeNoteDto>? ChangeNotes = null, ReviewFixDto? Fix = null, IReadOnlyList<BoardEvidenceDto>? Evidence = null)
{
  public static BoardEntryDto From(BoardEntry entry) => new(
    entry.PullRequest.Id, entry.PullRequest.Title, entry.PullRequest.FromBranch, entry.PullRequest.ToBranch,
    entry.Review is { } r ? new ReviewDto(r.ReviewedAt, r.DroppedFindings, r.Hunks.Select(HunkDto.From).ToList()) : null,
    entry.Findings.Select(FindingDto.From).ToList(),
    entry.Run?.TicketKey,
    entry.Run?.PromptVersion,
    entry.Run?.Night,
    ChangeNoteDto.Of(entry),
    entry.FixOffered ? ReviewFixDto.From(entry) : null,
    BoardEvidenceDto.Of(entry));
}

/// <summary>A factory pull request checked against the base branch's head (REQ-s7r2 AC3, AC5).</summary>
/// <param name="State"><c>UpToDate</c>, <c>BehindClean</c>, <c>BehindConflicts</c> or <c>NotChecked</c>.</param>
/// <param name="Reason">Why the check could not answer; <c>null</c> otherwise.</param>
public sealed record MainCheckDto(Factory.Core.Review.MainState State, string MainCommit, int CommitsBehind, IReadOnlyList<string> Conflicts, string? Reason)
{
  public static MainCheckDto From(Factory.Core.Review.MainCheck check) => new(check.State, check.MainCommit, check.CommitsBehind, check.Conflicts, check.Reason);
}

/// <summary>Why the agent changed a file (REQ-4gb8): its own account, untrusted text, shown as text only.</summary>
/// <param name="FixRun">Whether a review fix run wrote it (REQ-nj7d).</param>
public sealed record ChangeNoteDto(string Path, string Why, int RunId, bool FixRun)
{
  /// <summary>The notes of the run that opened the pull request, then those of each review fix run that pushed (its notes are about the pull request's code).</summary>
  public static IReadOnlyList<ChangeNoteDto> Of(BoardEntry entry) =>
    (entry.Run is { } opener ? NotesOf(opener, false) : [])
      .Concat(entry.FixRunsOrNone.Where(r => r.Status == RunStatus.Succeeded).SelectMany(r => NotesOf(r, true)))
      .ToList();

  private static IEnumerable<ChangeNoteDto> NotesOf(Run run, bool fix) =>
    (run.Result?.ChangeNotes ?? []).Select(n => new ChangeNoteDto(n.Path, n.Why, run.Id, fix));
}

/// <summary>The review fix of one pull request (REQ-nj7d AC2, AC7).</summary>
/// <param name="LeftToFix">How many accepted or posted findings no pushed review fix has taken.</param>
/// <param name="Refusal">Why a fix cannot start now; <c>null</c> when it can.</param>
/// <param name="Latest">The latest review fix run, if any.</param>
/// <param name="OnAcceptanceFiles">How many of those findings are about the factory's acceptance files, which a review fix
/// leaves to a person (REQ-nj7d AC10); not in <paramref name="LeftToFix"/>.</param>
public sealed record ReviewFixDto(int LeftToFix, string? Refusal, RunDto? Latest, int OnAcceptanceFiles = 0)
{
  public static ReviewFixDto From(BoardEntry entry) =>
    new(entry.LeftToFix.Count, entry.FixRefusal, entry.LatestFix is { } run ? RunDto.From(run) : null, entry.OnAcceptanceFiles.Count);
}

public sealed record ReviewDto(DateTimeOffset ReviewedAt, int DroppedFindings, IReadOnlyList<HunkDto> Hunks);

/// <summary>A reviewed hunk, highest risk first. Diff and context are repository content: show as text only.</summary>
public sealed record HunkDto(string FilePath, RiskTier Tier, string TierSource, IReadOnlyList<string> Signals, IReadOnlyList<string> Categories, string ContextName, string Diff, string Context, string SpecSection)
{
  public static HunkDto From(ReviewedHunk h) => new(h.FilePath, h.Tier, h.TierSource, h.Signals, h.Categories, h.ContextName, h.Diff, h.Context, h.SpecSection);
}

/// <param name="HunkIndex">Index into the review's hunks; outside them for a finding of an earlier review.</param>
/// <param name="FixRunId">The latest review fix run that took the finding (REQ-nj7d AC8); <c>null</c> before any.</param>
/// <param name="Escalation">Why a person must decide it, from the critic rounds before the pull request (REQ-mj26 AC10); <c>null</c> otherwise.</param>
/// <param name="ActedOn">A later review found its lines changed (REQ-007 AC15); a finding a pushed review fix took shows that run instead.</param>
public sealed record FindingDto(int Id, int HunkIndex, string FilePath, int Line, FindingSeverity Severity, string Reason, string Category, FindingStatus Status, FindingConfidence Confidence, int? FixRunId = null, string? Escalation = null, bool ActedOn = false)
{
  public static FindingDto From(ReviewFinding f) => new(f.Id, f.HunkIndex, f.FilePath, f.Line, f.Severity, f.Reason, f.Category, f.Status, f.Confidence, f.FixRunId, f.Escalation, f.ActedOnAt is not null);
}

/// <summary>One critic round of a run before its pull request (REQ-mj26 AC8, AC10); round 0 is the critics' first review.</summary>
/// <param name="Reviewed">Whether the critics reviewed the patch the round ended with; then <paramref name="Kept"/> and <paramref name="SentToFix"/> count.</param>
/// <param name="AgentNotes">The round's agent's open questions: untrusted text, shown as text only.</param>
public sealed record CriticRoundDto(int Round, string Outcome, bool Reviewed, int Kept, int SentToFix, IReadOnlyList<string> AgentNotes)
{
  public static CriticRoundDto From(CriticRound r) =>
    new(r.Round, r.Outcome, Factory.Core.Review.CriticRules.WasReviewed(r), r.Kept, r.SentToFix, r.AgentNotes.Split('\n', StringSplitOptions.RemoveEmptyEntries));
}

/// <summary>What the critic rounds left to a person (REQ-mj26 AC10); an empty <paramref name="FilePath"/> is about the run as a whole.</summary>
/// <param name="Finding">The critics' reason: untrusted text, shown as text only.</param>
public sealed record EscalationDto(string FilePath, int Line, string Category, string Finding, string Why)
{
  public static EscalationDto From(Escalation e) => new(e.FilePath, e.Line, e.Category, e.Finding, e.Why);
}

public sealed record DecisionRequest(bool Accept);

public sealed record PostedResponse(int Posted);

/// <summary>Health and settings (REQ-008, REQ-010).</summary>
/// <param name="GitHubToken">Where the GitHub token came from (<c>gh</c> or the stored secret), or <c>null</c> without the GitHub CLI's sign-in (ADR-0056).</param>
public sealed record HealthDto(
  string Mode,
  string Hosting,
  string IssueTracker,
  string Jira,
  string SourceControl,
  string BuildServer,
  IReadOnlyList<string> Executors,
  string ConfigDirectory,
  string? ConfigCommit,
  bool ConfigValid,
  IReadOnlyList<string> ConfigProblems,
  IReadOnlyList<string> RunTypes,
  NightWindow? Night,
  TicketSyncStatus? TicketSync,
  string? GitHubToken = null,
  IReadOnlyList<TokenDto>? Tokens = null,
  IReadOnlyList<RunBudgetDto>? Budgets = null);

/// <summary>
/// A token the orchestrator uses and its expiry (REQ-008 AC2), never its value. <see cref="State"/> is
/// <c>ExpiresSoon</c> from <see cref="TokenExpiry.WarningDays"/> days before the date.
/// </summary>
/// <param name="ExpiresOn">The last day it works, as recorded with <c>secrets set</c>; <c>null</c> when none was recorded.</param>
/// <param name="DaysLeft">Days until then; negative once expired.</param>
public sealed record TokenDto(string Secret, string For, bool Stored, bool Required, DateOnly? ExpiresOn, int? DaysLeft, TokenState State)
{
  public static TokenDto From(TokenExpiry token, DateOnly today) =>
    new(token.Secret, token.For, token.Stored, token.Required, token.ExpiresOn, token.DaysLeft(today), token.StateOn(today));
}

/// <summary>A new token from the health page (REQ-008 AC5): its value and last valid day. The value is never sent back.</summary>
public sealed record TokenRequest(string? Value, DateOnly? ExpiresOn);

/// <summary>The budget of one run (REQ-008 AC3): <c>default</c> from <c>budgets.yaml</c>, or a run type's own. <c>null</c> means no limit.</summary>
/// <param name="MaxAiCredits">GitHub AI Credits (ADR-2ksp).</param>
public sealed record RunBudgetDto(string RunType, decimal? MaxAiCredits, int? MaxTokens, int TimeoutMinutes)
{
  public static RunBudgetDto From(string runType, RunBudget budget) =>
    new(runType, budget.MaxAiCredits, budget.MaxTokens, (int)Math.Round(budget.Timeout.TotalMinutes));
}

/// <summary>The connectivity checks of the health page (REQ-008 AC1), run when asked.</summary>
public sealed record ConnectionsDto(DateTimeOffset CheckedAt, IReadOnlyList<ConnectionResult> Checks);

public sealed record AuditEntryDto(long Id, DateTimeOffset At, string Actor, string Action, string Target, string Details)
{
  public static AuditEntryDto From(AuditEntry e) => new(e.Id, e.At, e.Actor, e.Action, e.Target, e.Details);
}

/// <summary>The audit log page (REQ-009 AC2): entries newest first, and where one page more would reach.</summary>
/// <param name="Limit">How many entries one page holds.</param>
/// <param name="Older">The <c>from</c> that adds the next page of older entries; <c>null</c> when there are none.</param>
public sealed record AuditLogDto(IReadOnlyList<AuditEntryDto> Entries, int Limit, long? Older)
{
  public static AuditLogDto From(AuditPage page, int limit) => new(page.Entries.Select(AuditEntryDto.From).ToList(), limit, page.Older);
}

/// <summary>A ticket with an approved spec on the Plan page (REQ-034): the state of its plan and how many checks pass.</summary>
/// <param name="Writing">The write of the ticket's plan in progress (REQ-034 AC12), or <c>null</c>: the list says so instead of "Not planned".</param>
public sealed record PlanRowDto(string TicketKey, string Summary, int? PlanId, PlanState? State, int Tasks, int ChecksMet, int Checks, string? ApprovedBy, PlanWritingDto? Writing = null);

/// <summary>The plan page of one ticket: its approved spec, the rules and the plan, if one was written.</summary>
/// <param name="SpecApproved">Whether the ticket has an approved refinement; without one there is nothing to plan.</param>
/// <param name="RunTypes">The run types a plan can start (REQ-034 AC11), in the order of <c>run-types.yaml</c>.</param>
/// <param name="Requirements">The EARS sentence of each rule, in the order of <paramref name="Rules"/>; empty strings in older refinements (REQ-038).</param>
/// <param name="Writing">The write of the plan in progress (REQ-034 AC12), or <c>null</c>.</param>
/// <param name="WriteFailure">Why the last write failed, until the next write starts.</param>
public sealed record PlanViewDto(
  TicketDto Ticket, bool SpecApproved, IReadOnlyList<string> Rules, string Spec, PlanDto? Plan, IReadOnlyList<RunTypeChoiceDto> RunTypes,
  IReadOnlyList<string>? Requirements = null, PlanWritingDto? Writing = null, string? WriteFailure = null);

/// <summary>A plan write in progress (REQ-034 AC12): its step, and when and by whom it started.</summary>
/// <param name="Step"><c>Waiting</c>, <c>Research</c> (step 1 of 2) or <c>Plan</c> (step 2 of 2).</param>
/// <param name="Again">It replaces a draft ("Write plan again").</param>
public sealed record PlanWritingDto(PlanWritingStep Step, DateTimeOffset StartedAt, string StartedBy, bool Again)
{
  public static PlanWritingDto? From(PlanWritingState? state) =>
    state is null ? null : new(state.Step, state.StartedAt, state.StartedBy, state.Again);
}

/// <summary>A run type as the plan page offers it: its name, what it does, and the issue types that pick it.</summary>
public sealed record RunTypeChoiceDto(string Name, string Description, IReadOnlyList<string> IssueTypes)
{
  public static RunTypeChoiceDto From(RunTypeConfig runType) => new(runType.Name, runType.Description, runType.IssueTypeNames);
}

/// <summary>A plan after "Approve" or "Start run" (REQ-003 AC1): the plan, its run, and why the run did not start.</summary>
public sealed record PlanStartDto(PlanDto Plan, IReadOnlyList<string> Problems);

/// <summary>The run type a draft starts (REQ-034 AC11).</summary>
public sealed record PlanRunTypeRequest(string RunType);

/// <summary>A report run started with one button (REQ-024 AC4): triage, tech-debt scan, retrospective.</summary>
public sealed record ReportRunRequest(string RunType, string TicketKey);

/// <summary>A plan with its five checks and the risk of each task (REQ-034).</summary>
public sealed record PlanDto(
  int Id,
  string TicketKey,
  PlanState State,
  string Research,
  IReadOnlyList<PlanTaskDto> Tasks,
  string Risks,
  string Rollback,
  string OutOfScope,
  IReadOnlyList<string> OpenQuestions,
  IReadOnlyList<PlanDecisionDto> Decisions,
  IReadOnlyList<PlanCheckDto> Checks,
  string CreatedBy,
  DateTimeOffset CreatedAt,
  string? ApprovedBy,
  DateTimeOffset? ApprovedAt,
  string RunType,
  RunDto? Run,
  PlanSubIssuesDto SubIssues)
{
  /// <param name="runType">The run type the plan starts: its own, or the one its ticket's issue type picks (ADR-0051).</param>
  /// <param name="run">The latest run started from the plan.</param>
  /// <param name="subIssues">What approval writes to the tracker, or wrote (REQ-034 AC16).</param>
  public static PlanDto From(ImplementationPlan plan, IReadOnlyList<string> rules, IReadOnlyList<RiskZone> zones, string runType, Run? run, SubIssuePlan subIssues) => new(
    plan.Id, plan.TicketKey, plan.State, plan.Research,
    plan.Tasks.Select(t => PlanTaskDto.From(t, zones)).ToList(),
    plan.Risks, plan.Rollback, plan.OutOfScope, plan.OpenQuestions,
    plan.Decisions.Select(d => new PlanDecisionDto(d.Question, d.Answer, d.AnsweredBy)).ToList(),
    PlanReview.Checks(plan, rules).Select(c => new PlanCheckDto(c.Number, c.Label, c.Met, c.Problems)).ToList(),
    plan.CreatedBy, plan.CreatedAt, plan.ApprovedBy, plan.ApprovedAt,
    runType, run is null ? null : RunDto.From(run), PlanSubIssuesDto.Of(subIssues));
}

/// <summary>
/// The sub-issues a plan's approval writes, or wrote, under its ticket (REQ-034 AC16, ADR-d6mj).
/// </summary>
/// <param name="From"><c>plan-tasks</c>, <c>rules</c> or <c>none</c>, as <c>sub-issues.yaml</c> spells it.</param>
/// <param name="Items">In order; each with its key once written.</param>
/// <param name="Reason">Why approval writes none; <c>null</c> when it writes some.</param>
public sealed record PlanSubIssuesDto(string From, IReadOnlyList<PlanSubIssueDto> Items, string? Reason)
{
  public static PlanSubIssuesDto Of(SubIssuePlan plan) =>
    new(SubIssuesConfig.Spelling(plan.From), plan.SubIssues.Select(s => new PlanSubIssueDto(s.Summary, s.Key, s.NoLongerInPlan)).ToList(), plan.Reason);
}

/// <summary>One sub-issue of a plan: its title and, once written, its key in the tracker.</summary>
/// <param name="NoLongerInPlan">Written by an earlier approval for a task the plan no longer has; left in the tracker (REQ-034 AC18, ADR-v4w9).</param>
public sealed record PlanSubIssueDto(string Summary, string? Key, bool NoLongerInPlan = false);

/// <summary>One task; <see cref="Risk"/> is computed from <c>risk-zones.yaml</c>, not stored.</summary>
/// <param name="RiskFile">The file that sets the risk tier; <c>null</c> when no file is in a risk zone (REQ-034 AC13).</param>
/// <param name="RiskReason">The reason of that file's risk zone, from <c>risk-zones.yaml</c>.</param>
public sealed record PlanTaskDto(
  string Title, IReadOnlyList<string> Files, IReadOnlyList<int> Rules, string Check, TaskSize Size, RiskTier Risk,
  string? RiskFile = null, string? RiskReason = null)
{
  public static PlanTaskDto From(PlanTask task, IReadOnlyList<RiskZone> zones)
  {
    var source = PlanReview.RiskSourceOf(task, zones);
    return new(task.Title, task.Files, task.Rules, task.Check, task.Size, PlanReview.RiskOf(task, zones), source?.File, source?.Zone.Reason);
  }
}

public sealed record PlanCheckDto(int Number, string Label, bool Met, IReadOnlyList<string> Problems);

/// <summary>An open question a person answered on the plan (REQ-034 AC7).</summary>
public sealed record PlanDecisionDto(string Question, string Answer, string AnsweredBy);

/// <summary>A person's answer to one open question of a draft plan (REQ-034 AC7).</summary>
public sealed record PlanAnswerRequest(string Answer);

/// <summary>The edited draft plan (REQ-034 AC5).</summary>
public sealed record PlanEditRequest(IReadOnlyList<PlanTaskDraft> Tasks, string Risks, string Rollback, string OutOfScope, IReadOnlyList<string> OpenQuestions);

public sealed record PlanTaskDraft(string Title, IReadOnlyList<string> Files, IReadOnlyList<int> Rules, string Check, TaskSize Size);

/// <summary>What the agent is doing for a chat request in progress (REQ-002 AC29, ADR-0082).</summary>
public sealed record AgentActivityDto(string Step, string? Detail, int Actions, DateTimeOffset StartedAt)
{
  public static AgentActivityDto From(AgentActivityState state) => new(state.Step, state.Detail, state.Actions, state.StartedAt);
}
