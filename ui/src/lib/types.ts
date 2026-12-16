import type { PlanSubIssues } from './tracker.ts';
// The JSON shapes of the factory's API, written by hand from src/Factory.Web/Api/ApiContracts.cs
// (REQ-019) until an OpenAPI document generates them (docs/desktop-and-server.md, phase 1).
// Names are camelCase, enums are their names. Ticket, PR and repository text is untrusted:
// show it as text only (QUAL-004).

export type AttentionKind =
  | 'FixConfiguration'
  | 'RenewToken'
  | 'Refine'
  | 'ChooseTicket'
  | 'ApproveSpec'
  | 'WritePlan'
  | 'ReviewPlan'
  | 'PlanRun'
  | 'ReadReport'
  | 'DecideFindings'
  | 'CheckBudget';
export type RefinementState = 'Grilling' | 'Drafted' | 'Approved';
export type RunStatus = 'Planned' | 'Running' | 'Succeeded' | 'Failed' | 'Rejected' | 'Cancelled';

export interface Me {
  user: string;
  mode: string;
  /** Jira or GitHubIssues (REQ-039); missing from an older backend. */
  issueTracker?: string;
}

export interface Overview {
  items: AttentionItem[];
  stages: StageCount[];
  tickets: TicketRow[];
}

/** One thing that waits for a person; `page` is the route that clears it, e.g. `refinement/ACME-101`. */
export interface AttentionItem {
  kind: AttentionKind;
  stage: number | null;
  stageNumeral: string;
  subject: string;
  detail: string;
  action: string;
  ticketKey: string | null;
  runId: number | null;
  page: string;
}

export interface StageCount {
  stage: number;
  numeral: string;
  name: string;
  count: number;
}

export interface TicketRow {
  key: string;
  summary: string;
  jiraStatus: string;
  refinement: RefinementState | null;
  criteria: number;
}

export interface NightWindow {
  start: string;
  end: string;
  maxRunsPerNight: number;
  maxParallelRuns: number;
}

export interface Health {
  mode: string;
  /** Laptop, Desktop or Server (ADR-0030, ADR-0037). */
  hosting: string;
  /** Jira or GitHubIssues (REQ-039). */
  issueTracker: string;
  jira: string;
  sourceControl: string;
  buildServer: string;
  executors: string[];
  configDirectory: string;
  configCommit: string | null;
  configValid: boolean;
  configProblems: string[];
  runTypes: string[];
  night: NightWindow | null;
  ticketSync: TicketSyncStatus | null;
  /** Where the GitHub token came from (`gh` or the stored secret), or null without the GitHub CLI's sign-in (ADR-0056). */
  gitHubToken?: string | null;
  /** The tokens of the configured systems and their expiry (REQ-008 AC2); empty in demo mode. */
  tokens?: Token[];
  /** The default run budget first, then each run type's (REQ-008 AC3). */
  budgets?: RunBudget[];
}

/** Where a token stands against its recorded expiry date (REQ-008 AC2). */
export type TokenState = 'Unknown' | 'Valid' | 'ExpiresSoon' | 'Expired' | 'Missing';

/** A token the orchestrator uses, never its value. */
export interface Token {
  secret: string;
  for: string;
  stored: boolean;
  required: boolean;
  /** The last day it works, `yyyy-MM-dd`, or null when no date was recorded. */
  expiresOn: string | null;
  daysLeft: number | null;
  state: TokenState;
}

/** One run budget; null means no limit of that kind. */
export interface RunBudget {
  runType: string;
  /** GitHub AI Credits (ADR-2ksp); 1 AIC is USD 0.01. */
  maxAiCredits: number | null;
  maxTokens: number | null;
  timeoutMinutes: number;
}

/** One connectivity check (REQ-008 AC1). */
export interface ConnectionResult {
  system: string;
  reachable: boolean;
  /** What the system answered, or why the check failed. Shown as text. */
  detail: string;
  milliseconds: number;
}

export interface Connections {
  checkedAt: string;
  checks: ConnectionResult[];
}

/** How the last ticket sync from Jira ended (REQ-031 AC5): a count, or the error that stopped it. */
export interface TicketSyncStatus {
  at: string;
  tickets: number | null;
  error: string | null;
}

export interface AuditEntry {
  id: number;
  at: string;
  actor: string;
  action: string;
  target: string;
  details: string;
}

/** The audit log page (REQ-009 AC2): entries newest first. */
export interface AuditLog {
  entries: AuditEntry[];
  /** How many entries one page holds. */
  limit: number;
  /** The `from` that adds the next page of older entries; null when there are none. */
  older: number | null;
}

export interface RunSummary {
  id: number;
  ticketKey: string;
  runType: string;
  promptVersion: string;
  executor: string;
  status: RunStatus;
  startsNow: boolean;
  abTest: boolean;
  /** For a review fix run: the run whose pull request it fixes (REQ-nj7d AC7); null for every other run. */
  fixOfRunId?: number | null;
}

export interface ReportRow {
  run: RunSummary;
  failureCategory: string | null;
  scenariosPassed: number | null;
  scenariosTotal: number | null;
  verified: boolean;
  testsPassed: number;
  testsFailed: number;
  tokens: number | null;
  pullRequestId: number | null;
  branch: string | null;
  guardFindings: string[];
  scenarioFailures: string[];
  /** How the run stopped, e.g. "finished" or "timed out"; null while it is planned or running (REQ-006 AC9). */
  stopReason: string | null;
  /** Steps the agent took; null without a result. */
  steps: number | null;
  /** How long the executor ran, e.g. "7 min"; null without a result. */
  duration: string | null;
  /** The run type's token limit as factory/ sets it now; null without one. */
  tokenBudget: number | null;
  /** Files the patch changed that the approved plan does not list (REQ-006 AC8). */
  unplannedFiles: string[];
  /** The diff size: lines the patch adds and removes (REQ-035 AC6); null without a result. */
  changedLines: number | null;
  /** Mutants of the changed code the tests killed (REQ-bgg8 AC5); null when mutation testing did not run. */
  mutantsKilled: number | null;
  /** Mutants that count for the score; null when mutation testing did not run. */
  mutantsCounted: number | null;
  /** Why the mutation score flags the run (REQ-bgg8 AC6); null when it does not. */
  mutationFlag: string | null;
}

/** One run: its row of the Implementation page and what it did and why it stopped (REQ-006 AC9). */
export interface RunDetail {
  row: ReportRow;
  /** False while the run is planned or running: it has no result yet. */
  ended: boolean;
  /** The run report's summary, with the factory's reason when the run failed (REQ-006 AC10). */
  summary: string;
  stepsTaken: string[];
  openQuestions: string[];
  /** Empty when no test ran. */
  testCommand: string;
  /** The end of the test command's output; the verification's when it ran. */
  testOutput: string;
  patch: string;
  model: string | null;
  baseCommit: string;
  /** The last lines of the agent's trajectory (JSON lines). */
  trajectory: string[];
  /** How many lines the stored trajectory holds. */
  trajectoryLines: number;
  /** While the run runs: what it is doing now (REQ-006 AC11); null once it ended, while planned, or after a restart of the backend. */
  progress: RunProgress | null;
  /** The run failed, was rejected or cancelled, or is blocked, and nobody marked its report as read (REQ-016 AC7). */
  reportUnread: boolean;
  /** Mutation testing in words, e.g. "10 of 12 mutants killed (83%)" or "not run: …" (REQ-bgg8 AC5); null for a run type without it. */
  mutation: string | null;
  /** The surviving mutants by file, line and mutator. */
  survivors: string[];
  /** While the run is planned: why it waits for a run that changes the same files (REQ-bzw6 AC6); null otherwise. */
  waits?: string | null;
  /** The critic rounds before the pull request, round 0 first (REQ-mj26 AC10); empty when the run had none. */
  criticRounds?: CriticRound[];
  /** What the critic rounds left to a person, and why (REQ-mj26 AC10). */
  escalations?: Escalation[];
  /** The run's evidence bundle (REQ-j3p3 AC6, AC11). */
  evidence?: Evidence | null;
}

/** A run's evidence bundle as its page shows it (REQ-j3p3 AC6, AC11). */
export interface Evidence {
  /** `Pending` while the run has not ended; `Refused` when it was not stored; `Before` for a run that ended before evidence bundles existed. */
  state: 'Written' | 'Pending' | 'Refused' | 'Before' | 'Removed';
  /** With `Removed` the hash recorded before the files went, when the run had a bundle. */
  sha256: string | null;
  writtenAt: string | null;
  /** The zip's size in bytes. */
  size: number | null;
  /** The files the run did not produce, as "path: reason" (AC3). */
  missing: string[];
  /** Why it was not stored (AC4); null otherwise. */
  refusal: string | null;
  /** When the factory removed the run's files because the run was older than the retention time (REQ-h8t7 AC4). */
  removedAt?: string | null;
}

/** The result of checking a stored evidence bundle (REQ-j3p3 AC7). */
export interface EvidenceCheck {
  intact: boolean;
  /** What no longer matches: the zip, its checksum file or files inside it. */
  mismatches: string[];
  checkedAt: string;
}

/** A run's evidence bundle as the review board names it (REQ-j3p3 AC12). */
export interface BoardEvidence {
  runId: number;
  fixRun: boolean;
  /** The first 12 characters of its SHA-256. */
  shortSha256: string;
}

/** What a running run is doing (REQ-006 AC11, ADR-0084). */
export interface RunProgress {
  /** The step the run is in, in words, e.g. "agent working". */
  phase: string;
  phaseStartedAt: string;
  startedAt: string;
  /** The tokens so far; null while the executor reported none (a build agent reports them at the end). */
  tokens: number | null;
  /** The last lines of the trajectory so far (JSON lines), oldest first. */
  trajectory: string[];
  trajectoryLines: number;
}

/** The runs of one experiment group side by side (REQ-035 AC6). */
export interface Experiment {
  group: string;
  ticketKey: string;
  runs: ReportRow[];
  /** The run id of the better version, or null while a run has not ended or when none could be scored. */
  better: number | null;
  /** Runs of the group that have not ended yet; the better version is named only when this is 0. */
  waiting: number;
}

export interface Suggestion {
  ticketKey: string;
  runId: number;
  question: string;
  target: string;
}

/** The latest runs, newest first: the Implementation page (REQ-006). */
export interface RunList {
  rows: ReportRow[];
  /** How many runs one page of the list holds. */
  limit: number;
  /** The `from` that adds the next page of older runs (REQ-006 AC1); null when there are none. */
  older: number | null;
}

/** A rate as a count and its base (REQ-035 AC7); a base of 0 means there is nothing to rate. */
export interface Ratio {
  count: number;
  of: number;
}

/** The factory's metrics (REQ-035); durations are already formatted, e.g. "3 h 20 min". */
export interface Metrics {
  endedRuns: number;
  leadTime: {
    runs: number;
    medianLead: string | null;
    /** Work ÷ lead time in whole percent; null without lead time. */
    flowEfficiency: number | null;
    work: string;
    lead: string;
    reviewedRuns: number;
    medianReview: string | null;
    rework: Ratio;
  };
  autonomy: {
    withoutHelp: Ratio;
    scenariosPassed: Ratio;
    rejected: Ratio;
    causes: { category: string; runs: number }[];
  };
  cost: {
    tokens: number;
    medianPerRun: number | null;
    pullRequests: number;
    perPullRequest: number | null;
    overBudget: Ratio;
  };
  gates: { name: string; station: Station; passed: Ratio }[];
  noise: Ratio;
  /** Posted findings acted on, of the posted ones (REQ-035 AC10). */
  commentsActedOn: Ratio;
  experiments: Experiment[];
  /** Findings of report-level runs such as the tech-debt scan (REQ-025). */
  findings: ScanFinding[];
  suggestions: Suggestion[];
}

export interface ScanFinding {
  ticketKey: string;
  runId: number;
  runType: string;
  text: string;
}

/** The stations a run passes, in order (REQ-023). */
export type Station = 'Refinement' | 'Planning' | 'Implementation' | 'Verification' | 'Review';

/** Time per station (REQ-023); durations are already formatted, e.g. "3 h 20 min". */
export interface StationReport {
  stationOrder: Station[];
  stations: StationSummary[];
  bottleneck: Station | null;
  flows: TicketFlow[];
}

export interface StationSummary {
  station: Station;
  runs: number;
  medianWait: string;
  medianWork: string;
  medianLead: string;
}

export interface TicketFlow {
  runId: number;
  ticketKey: string;
  runType: string;
  lead: string;
  stations: StationSpan[];
}

export interface StationSpan {
  station: Station;
  wait: string;
  work: string;
  lead: string;
}

/** 'Plan' is only where a refinement saved before ADR-0048 may stand. */
export type RefinementStep = 'Idea' | 'Why' | 'Rules' | 'Examples' | 'Plan' | 'Done';
export type ChatAuthor = 'Agent' | 'User';

export interface Ticket {
  key: string;
  summary: string;
  description: string;
  acceptanceCriteria: string[];
  jiraStatus: string;
  /** The Jira issue type (Story, Bug, …); it picks the run type (ADR-0051). */
  issueType: string;
  /** The issue's page in Jira or on GitHub (REQ-002 AC28); null in demo mode and before the issue exists. */
  url?: string | null;
}

/** The refinement page: the ticket and its latest refinement, null until one is started. */
export interface RefinementView {
  ticket: Ticket;
  refinement: Refinement | null;
  /** The issue types a new feature can be created as, the default first (REQ-jby9 AC4); empty or missing for a ticket. */
  featureIssueTypes?: string[] | null;
}

export interface Refinement {
  id: number;
  ticketKey: string;
  state: RefinementState;
  step: RefinementStep;
  /** The rule the current question is about, if any. */
  currentRule: string | null;
  messages: ChatMessage[];
  /** The agent's proposed answer, shown in its turn with an Accept button (REQ-002 AC7). */
  suggestion: string;
  spec: string;
  subTasks: SubTask[];
  /** Shown to the signed-in user only; never sent to Jira or an agent (QUAL-002). */
  hiddenScenarios: FeatureFile[];
  /** One feature file per rule from its visible examples; they go to the agent and to Jira (REQ-038). */
  visibleScenarios: FeatureFile[];
  /** The rules with their EARS sentence, pattern and examples (REQ-038). */
  rules: Rule[];
  definitionOfReady: ReadyCheck[];
  approvedBy: string | null;
  approvedAt: string | null;
  /** Who last withdrew the approval (REQ-002 AC36, ADR-r836); the spec comment stays in the tracker. */
  withdrawnBy?: string | null;
  withdrawnAt?: string | null;
  /** The grilling round waiting for an answer; empty when none is open (REQ-002 AC16). */
  round: Clarification[];
  /** Every grilling question asked: answered ones are decisions, the others open questions (REQ-002 AC20). */
  clarifications: Clarification[];
  /** Refined without a Jira ticket; `ticketKey` is empty until the approval creates the issue (REQ-037). */
  newFeature: boolean;
  /** Extra context for the agent (REQ-037), without its content. */
  context: ContextItem[];
  /** Behaviour must not change: the hidden scenarios must already pass (REQ-002 AC22). */
  refactoring: boolean;
  /** The last check against today's code; null until someone runs it (ADR-0050). */
  scenarioCheck: ScenarioCheck | null;
  /** A new feature's name, empty until the agent names it from the idea (REQ-037 AC14); empty for a ticket. */
  featureName: string;
  /** The accepted idea; empty until the developer accepts it (REQ-002 AC7). */
  idea: string;
  /** The accepted why; empty until the developer accepts it (REQ-002 AC7). */
  why: string;
  /** What the agent found in the code before its first question, and again for the rules (REQ-002 AC25, ADR-0073). */
  codeResearch: CodeResearch;
  /** The issue type a new feature is created as; empty for the tracker's default (REQ-jby9 AC4). */
  featureIssueType: string;
  /** The step definitions the check wrote for the scenarios; approving the draft approves them (REQ-qj87 AC5). */
  acceptanceSteps: AcceptanceSteps | null;
  /** The check against today's code in progress (REQ-002 AC35, ADR-mj3n). */
  checking?: ScenarioCheckRun | null;
  /** Why the last check failed, until the next check starts (REQ-002 AC35). */
  checkFailure?: string | null;
  /** The factory starts the check on its own once the draft settles (REQ-002 AC35). */
  autoCheck?: boolean;
  /** Drafts keep examples back as hidden scenarios (Factory:Scenarios:Hidden, REQ-038 AC10). */
  hiddenScenariosOn?: boolean;
}

/** The step a check against today's code is on (REQ-002 AC35). */
export type ScenarioCheckStep = 'Waiting' | 'Steps' | 'Scenarios';

/** A check against today's code in progress (REQ-002 AC35). */
export interface ScenarioCheckRun {
  step: ScenarioCheckStep;
  startedAt: string;
  startedBy: string;
  /** The factory started it on its own. */
  automatic: boolean;
  /** The commit it runs on, once the mirror is refreshed. */
  commit: string | null;
}

/** Step definitions the factory wrote, and the code they call that does not exist yet (REQ-qj87, ADR-phw6). */
export interface AcceptanceSteps {
  at: string;
  /** False when the hidden scenarios changed since: the next check writes them again. */
  current: boolean;
  /** The test project they run in. */
  project: string;
  /** The factory generates that project; its file is among `files`. */
  projectGenerated: boolean;
  /** `fileName` is the repository-relative path. */
  files: FeatureFile[];
  /** Signatures the agent adds; also in the spec's "Code seam" section. */
  seam: string[];
  unwritten: UnwrittenStep[];
  /** How often the step writer repaired them until they built on today's code (REQ-qj87 AC15). */
  repairs: number;
}

export interface UnwrittenStep {
  step: string;
  reason: string;
}

/** What the code already does for the ticket and, roughly, what is to change (REQ-002 AC25, ADR-0073). */
export interface CodeResearch {
  existing: string[];
  changes: string[];
  /** The latest read failed; the refinement went on with the lists of the read before, if any. */
  failed: boolean;
  /** Idea: read before the first question; Rules: read again once the idea and the why were known. */
  readAt: RefinementStep | null;
}

/** The draft's hidden scenarios on today's code (REQ-002 AC22). */
export interface ScenarioCheck {
  commit: string;
  at: string;
  /** False when the hidden scenarios changed since the check. */
  current: boolean;
  outcomes: ScenarioCheckOutcome[];
}

export interface ScenarioCheckOutcome {
  feature: string;
  scenario: string;
  /**
   * unbound: a step has no binding (blocks approval, ADR-0081); needs-seam: does not build only for want of the code
   * seam (REQ-qj87 AC6); not-run: the scenarios did not build or gave no result.
   */
  result: 'fails' | 'unbound' | 'needs-seam' | 'not-run' | 'passes';
  message: string;
}

/** A grilling question; an empty answer marks it open (REQ-002 AC16-AC20). */
export interface Clarification {
  /** Addresses an open question when it is answered in the draft. */
  index: number;
  step: RefinementStep;
  rule: string | null;
  title: string;
  question: string;
  recommendation: string;
  answer: string;
  /** Up to two other answers, each with what it leads to; mostly none (ADR-k2d5). */
  alternatives: Alternative[];
}

/** An answer to a grilling question other than the recommendation, and its consequence in one line (ADR-k2d5). */
export interface Alternative {
  answer: string;
  consequence: string;
}

export type ContextKind = 'File' | 'JiraIssue' | 'GitHubIssue';

/** An item of refinement context (REQ-037): a text file, a Jira issue or a GitHub issue. */
export interface ContextItem {
  kind: ContextKind;
  /** The file name, the Jira key or `owner/repo#123`. */
  reference: string;
  /** e.g. `Jira ACME-103`. */
  label: string;
  /** The file name or the issue's summary; untrusted text, shown as text only. */
  title: string;
  characters: number;
  truncated: boolean;
  addedBy: string;
  addedAt: string;
}

/** A new feature that is not approved yet, as the Refine page lists it (REQ-037). */
export interface NewFeatureRow {
  id: number;
  summary: string;
  state: RefinementState;
}

export interface ChatMessage {
  from: ChatAuthor;
  text: string;
  at: string;
}

export interface SubTask {
  summary: string;
  description: string;
  jiraKey: string | null;
}

/** A Gherkin feature file: a visible one, or a hidden one of the holdout set (REQ-038). */
export interface FeatureFile {
  fileName: string;
  content: string;
}

/** A rule of the draft (REQ-038). */
export interface Rule {
  name: string;
  /** The EARS sentence; empty in refinements drafted before REQ-038. */
  requirement: string;
  /** e.g. `event-driven`; null when the rule is not EARS. */
  pattern: string | null;
  examples: Example[];
}

/** A Given/When/Then example and whether it is kept back as a hidden scenario. */
export interface Example {
  text: string;
  hidden: boolean;
}

export interface ReadyCheck {
  label: string;
  met: boolean;
}

/** The refinement after an answer; `problem` says why an answer was refused. */
export interface ReplyResponse {
  refinement: Refinement;
  accepted: boolean;
  problem: string | null;
}

export interface Planner {
  /** The night as yyyy-MM-dd. */
  night: string;
  budget: { runs: number; maxRuns: number; tokens: number };
  runTypes: RunType[];
  executors: string[];
  /** The tickets whose latest approved spec has an approved plan (REQ-034); only they can start. */
  approvedPlans: Ticket[];
  runs: RunSummary[];
}

export type PlanState = 'Drafted' | 'Approved';
export type TaskSize = 'S' | 'M' | 'L';

/** A ticket with an approved spec on the plan list; `planId` is null until a plan was written. */
export interface PlanRow {
  ticketKey: string;
  summary: string;
  planId: number | null;
  state: PlanState | null;
  tasks: number;
  checksMet: number;
  checks: number;
  approvedBy: string | null;
  /** The write of its plan in progress (REQ-034 AC12); the list says so instead of "Not planned". */
  writing?: PlanWriting | null;
}

/** The plan page of one ticket: its approved spec, the rules and the plan, if one was written. */
export interface PlanView {
  ticket: Ticket;
  specApproved: boolean;
  rules: string[];
  spec: string;
  plan: Plan | null;
  /** The EARS sentence of each rule, in the order of `rules`; empty strings in older refinements (REQ-038). */
  requirements?: string[] | null;
  /** The run types a plan can start, in the order of run-types.yaml. */
  runTypes: RunTypeChoice[];
  /** The write of the plan in progress (REQ-034 AC12); null when none is. */
  writing?: PlanWriting | null;
  /** Why the last write failed, until the next write starts. */
  writeFailure?: string | null;
}

/** The step a plan write is on: waiting for another write, then research (1 of 2), then plan (2 of 2). */
export type PlanWritingStep = 'Waiting' | 'Research' | 'Plan';

/** A plan write in progress (REQ-034 AC12, ADR-0076). */
export interface PlanWriting {
  step: PlanWritingStep;
  startedAt: string;
  startedBy: string;
  /** It replaces a draft ("Write plan again"). */
  again: boolean;
}

/** A run type as the plan page offers it (REQ-034 AC11). */
export interface RunTypeChoice {
  name: string;
  description: string;
  issueTypes: string[];
}

/** A plan after "Approve and start" or "Start run": why its run did not start, if it did not. */
export interface PlanStart {
  plan: Plan;
  problems: string[];
}

/** An implementation plan with its five checks (REQ-034). */
export interface Plan {
  id: number;
  ticketKey: string;
  state: PlanState;
  research: string;
  tasks: PlanTask[];
  risks: string;
  rollback: string;
  outOfScope: string;
  openQuestions: string[];
  /** The open questions a person answered on the plan (REQ-034 AC7). */
  decisions: PlanDecision[];
  checks: PlanCheck[];
  createdBy: string;
  createdAt: string;
  approvedBy: string | null;
  approvedAt: string | null;
  /** The run type approval starts. */
  runType: string;
  /** The latest run started from the plan. */
  run: RunSummary | null;
  /** What approval writes to the tracker, or wrote (REQ-034 AC16). */
  subIssues: PlanSubIssues;
}

/** An open question of a plan and a person's answer to it (REQ-034 AC7). */
export interface PlanDecision {
  question: string;
  answer: string;
  answeredBy: string;
}

/** One task; `rules` are 1-based rule numbers of the spec, `risk` comes from risk-zones.yaml. */
export interface PlanTask {
  title: string;
  files: string[];
  rules: number[];
  check: string;
  size: TaskSize;
  risk: RiskTier;
  /** The file that sets the risk tier; null when no file is in a risk zone (REQ-034 AC13). */
  riskFile?: string | null;
  /** The reason of that file's zone in risk-zones.yaml. */
  riskReason?: string | null;
}

export interface PlanCheck {
  number: number;
  label: string;
  met: boolean;
  problems: string[];
}

export interface RunType {
  name: string;
  description: string;
  defaultPromptVersion: string;
  promptVersions: string[];
  /** report, branch or pull-request; report runs start with a button (REQ-003 AC10). */
  autonomy: string;
}

export interface PlanRunsResponse {
  accepted: boolean;
  problems: string[];
  runs: RunSummary[];
}

export type RiskTier = 'Low' | 'Medium' | 'High';
export type FindingSeverity = 'Info' | 'Minor' | 'Major' | 'Critical';

/** How sure the reviewer is of a finding (REQ-007 AC14). */
export type FindingConfidence = 'Low' | 'Medium' | 'High';
/** `Fixed`: a review fix run addressed the accepted finding and pushed (REQ-nj7d AC6). */
export type FindingStatus = 'Open' | 'Accepted' | 'Dismissed' | 'Posted' | 'Fixed';

/** An open factory pull request on the review board; `review` is null until it was reviewed. */
export interface BoardEntry {
  pullRequestId: number;
  title: string;
  fromBranch: string;
  toBranch: string;
  review: Review | null;
  findings: Finding[];
  /** The ticket of the run that opened it (REQ-026 AC10); null when the run is not known. */
  ticketKey: string | null;
  /** That run's prompt version, such as `v1`; null when the run is not known. */
  promptVersion: string | null;
  /** The night of that run (`yyyy-MM-dd`); null when the run is not known. */
  night: string | null;
  /** The agent's reason per changed file (REQ-4gb8): its own account, untrusted text, shown as text only. */
  changeNotes?: ChangeNote[] | null;
  /** The review fix of the pull request (REQ-nj7d); null when the configuration offers none. */
  fix?: ReviewFix | null;
  /** The evidence bundles of the run that opened it and of each review fix run that pushed (REQ-j3p3 AC12). */
  evidence?: BoardEvidence[] | null;
}

/** A factory pull request checked against the base branch's head (REQ-s7r2 AC3). */
export interface MainCheck {
  state: 'UpToDate' | 'BehindClean' | 'BehindConflicts' | 'NotChecked';
  mainCommit: string;
  commitsBehind: number;
  conflicts: string[];
  /** Why the check could not answer; null otherwise. */
  reason: string | null;
}

/** Why the agent changed one file (REQ-4gb8 AC3). */
export interface ChangeNote {
  path: string;
  why: string;
  runId: number;
  /** Whether a review fix run wrote it (REQ-nj7d). */
  fixRun: boolean;
}

/** The review fix of one pull request (REQ-nj7d AC2, AC7). */
export interface ReviewFix {
  /** Accepted or posted findings no pushed review fix has taken. */
  leftToFix: number;
  /** Why a fix cannot start now; null when it can. */
  refusal: string | null;
  /** The latest review fix run, if any. */
  latest: RunSummary | null;
  /** Accepted findings about the factory's acceptance files, which a review fix leaves to a person (REQ-nj7d AC10). */
  onAcceptanceFiles?: number;
}

export interface Review {
  reviewedAt: string;
  droppedFindings: number;
  /** Highest risk first. Diff and context are repository content: text only. */
  hunks: Hunk[];
}

export interface Hunk {
  filePath: string;
  tier: RiskTier;
  tierSource: string;
  signals: string[];
  categories: string[];
  contextName: string;
  diff: string;
  context: string;
  specSection: string;
}

export interface Finding {
  id: number;
  /** Index into the review's hunks; outside them for a finding of an earlier review. */
  hunkIndex: number;
  filePath: string;
  line: number;
  severity: FindingSeverity;
  reason: string;
  category: string;
  status: FindingStatus;
  /** The lower of the two reviewer passes' confidences. */
  confidence: FindingConfidence;
  /** The latest review fix run that took the finding (REQ-nj7d); null before any. */
  fixRunId?: number | null;
  /** Why a person must decide it, from the critic rounds before the pull request (REQ-mj26 AC9); null otherwise. */
  escalation?: string | null;
  /** A later review found its lines changed (REQ-007 AC15). */
  actedOn?: boolean;
}

/** One critic round of a run before its pull request (REQ-mj26 AC8); round 0 is the critics' first review. */
export interface CriticRound {
  round: number;
  outcome: string;
  /** Whether the critics reviewed the patch the round ended with; then kept and sentToFix count. */
  reviewed: boolean;
  kept: number;
  sentToFix: number;
  /** The round's agent's open questions: untrusted text, shown as text only. */
  agentNotes: string[];
}

/** What the critic rounds left to a person (REQ-mj26 AC10); an empty filePath is about the run as a whole. */
export interface Escalation {
  filePath: string;
  line: number;
  category: string;
  /** The critics' reason: untrusted text. */
  finding: string;
  why: string;
}
