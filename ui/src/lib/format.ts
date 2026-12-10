import type { Hunk, PlanRow, RefinementState, RefinementStep, ReportRow, RunStatus, TicketSyncStatus } from './types';

/** "1 open", "3 open"; "1 ticket", "4 tickets". */
export function tally(count: number, one: string, many: string): string {
  return `${count} ${count === 1 ? one : many}`;
}

/** The refinement column of the ticket list. */
export function refinementName(state: RefinementState | null): string {
  return state ?? 'Not refined';
}

/** The CSS class of a run's state badge (app.css: filled for success, bad for failure). */
export function runStateClass(status: RunStatus): string {
  switch (status) {
    case 'Succeeded':
      return 'filled';
    case 'Failed':
    case 'Rejected':
    case 'Cancelled':
      return 'bad';
    default:
      return '';
  }
}

/** "2026-12-07T03:04:05Z" → "2026-12-07 03:04", in UTC like the audit log page. */
export function utcMinute(iso: string): string {
  const date = new Date(iso);
  const pad = (n: number) => String(n).padStart(2, '0');
  return `${date.getUTCFullYear()}-${pad(date.getUTCMonth() + 1)}-${pad(date.getUTCDate())} ${pad(date.getUTCHours())}:${pad(date.getUTCMinutes())}`;
}

/** The health page's line for the last ticket sync (REQ-031 AC5). */
export function ticketSyncText(sync: TicketSyncStatus | null): string {
  if (sync === null) {
    return 'Not synced yet';
  }

  return sync.error === null
    ? `${tally(sync.tickets ?? 0, 'ticket', 'tickets')} at ${utcMinute(sync.at)} UTC`
    : `Failed at ${utcMinute(sync.at)} UTC: ${sync.error}`;
}

/** "2026-12-07" → "7 Dec 2026". */
export function nightName(night: string): string {
  const [year, month, day] = night.split('-').map(Number);
  const months = ['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec'];
  return `${day} ${months[month - 1]} ${year}`;
}

/** The night `days` after `night` (before it when negative), as yyyy-MM-dd: ("2026-12-01", -1) → "2026-11-30". */
export function nightAfter(night: string, days: number): string {
  const [year, month, day] = night.split('-').map(Number);
  return new Date(Date.UTC(year, month - 1, day + days)).toISOString().slice(0, 10);
}

/** Today's date where the browser is, as yyyy-MM-dd: the latest night the report can have runs for. */
export function today(now: Date = new Date()): string {
  const pad = (n: number) => String(n).padStart(2, '0');
  return `${now.getFullYear()}-${pad(now.getMonth() + 1)}-${pad(now.getDate())}`;
}

/** A run's checks that failed, in words: "1 hidden scenario failed · 2 patch guard findings"; empty when none did (REQ-006 AC10). */
export function runProblems(row: ReportRow): string {
  const parts: string[] = [];
  if (row.scenarioFailures.length > 0) {
    parts.push(`${row.scenarioFailures.length} hidden ${row.scenarioFailures.length === 1 ? 'scenario' : 'scenarios'} failed`);
  }
  if (row.guardFindings.length > 0) {
    parts.push(plural(row.guardFindings.length, 'patch guard finding'));
  }
  return parts.join(' · ');
}

/** "03:00:00" → "03:00". */
export function clock(time: string): string {
  return time.slice(0, 5);
}

/** 12345 → "12,345". */
export function thousands(n: number): string {
  return n.toLocaleString('en-US');
}

/** "4 of 5", or "–" when the run has no hidden-scenario score. */
export function scenarioScore(row: ReportRow): string {
  return row.scenariosTotal ? `${row.scenariosPassed} of ${row.scenariosTotal}` : '–';
}

/** "12 passed, 0 failed", or "–" when the run was not verified. */
export function testResult(row: ReportRow): string {
  return row.verified ? `${row.testsPassed} passed, ${row.testsFailed} failed` : '–';
}

/** How many runs of the report have a status. */
export function countRuns(rows: ReportRow[], ...statuses: RunStatus[]): number {
  return rows.filter((r) => statuses.includes(r.run.status)).length;
}

/** The refinement state as the refinement pages name it. */
export function refinementLabel(state: RefinementState | null): string {
  switch (state) {
    case null:
      return 'Not refined';
    case 'Grilling':
      return 'In conversation';
    case 'Drafted':
      return 'Draft ready';
    default:
      return state;
  }
}

/** The button of a ticket in the refinement list. */
export function refinementAction(state: RefinementState | null): string {
  switch (state) {
    case null:
      return 'Refine';
    case 'Grilling':
      return 'Continue';
    case 'Drafted':
      return 'Review draft';
    default:
      return 'View';
  }
}

/** The plan state of a row on the plan list (REQ-034). */
export function planLabel(row: Pick<PlanRow, 'state' | 'checksMet' | 'checks'>): string {
  switch (row.state) {
    case null:
      return 'Not planned';
    case 'Drafted':
      return row.checksMet === row.checks ? 'Ready to approve' : 'Draft';
    default:
      return 'Approved';
  }
}

/** The button of a ticket on the plan list. */
export function planAction(row: Pick<PlanRow, 'state'>): string {
  switch (row.state) {
    case null:
      return 'Write plan';
    case 'Drafted':
      return 'Review plan';
    default:
      return 'View';
  }
}

/** The steps of the refinement conversation, in order; Done is after the last. */
export const REFINEMENT_STEPS: readonly RefinementStep[] = ['Idea', 'Why', 'Rules', 'Examples', 'Plan'];

/** The name of a refinement step. */
export function stepName(step: RefinementStep): string {
  return step === 'Why' ? 'Why it matters' : step;
}

/** Whether the conversation is past `step`. */
export function stepDone(current: RefinementStep, step: RefinementStep): boolean {
  const order = [...REFINEMENT_STEPS, 'Done'];
  return order.indexOf(current) > order.indexOf(step);
}

/** The non-empty, trimmed lines of a text area. */
export function lines(text: string): string[] {
  return text
    .split(/\r?\n/)
    .map((l) => l.trim())
    .filter((l) => l.length > 0);
}

/** "1 finding", "3 findings". */
export function plural(count: number, noun: string): string {
  return `${count} ${noun}${count === 1 ? '' : 's'}`;
}

/** Why a hunk has its risk tier (Factory.Core ReviewRules). */
export function tierText(hunk: Hunk): string {
  const source = hunk.tierSource;
  const raised = 'reviewer above zone: ';
  if (source.startsWith('zone: ')) {
    return `Risk zone: ${source.slice(6).replace(/\.+$/, '')}.`;
  }

  if (source.startsWith(raised)) {
    return `Raised by the reviewer above the risk zone: ${source.slice(raised.length).replace(/\.+$/, '')}.`;
  }

  return source === 'reviewer' ? "Tier from the reviewer's classification." : 'Tier from the change size.';
}
