// The JSON shapes of the factory's API, written by hand from src/Factory.Web/Api/ApiContracts.cs
// (REQ-019) until an OpenAPI document generates them (docs/desktop-and-server.md, phase 1).
// Names are camelCase, enums are their names. Ticket, PR and repository text is untrusted:
// show it as text only (QUAL-004).

export type AttentionKind = 'FixConfiguration' | 'Refine' | 'ApproveSpec' | 'PlanRun' | 'ReadReport' | 'DecideFindings';
export type RefinementState = 'Grilling' | 'Drafted' | 'Approved';
export type RunStatus = 'Planned' | 'Running' | 'Succeeded' | 'Failed' | 'Rejected' | 'Cancelled';

export interface Me {
  user: string;
  mode: string;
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
  jira: string;
  bitbucket: string;
  teamCity: string;
  executors: string[];
  configDirectory: string;
  configCommit: string | null;
  configValid: boolean;
  configProblems: string[];
  runTypes: string[];
  night: NightWindow | null;
}

export interface AuditEntry {
  at: string;
  actor: string;
  action: string;
  target: string;
  details: string;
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
}

export interface Experiment {
  group: string;
  ticketKey: string;
  runIds: number[];
  /** The run id of the better version, or null when none could be scored. */
  better: number | null;
}

export interface Suggestion {
  ticketKey: string;
  runId: number;
  question: string;
  target: string;
}

export interface MorningReport {
  /** The night as yyyy-MM-dd. */
  night: string;
  rows: ReportRow[];
  experiments: Experiment[];
  suggestions: Suggestion[];
}
