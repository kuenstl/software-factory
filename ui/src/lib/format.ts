import type { RefinementState, ReportRow, RunStatus } from './types';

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

/** "2026-12-07" → "7 Dec 2026". */
export function nightName(night: string): string {
  const [year, month, day] = night.split('-').map(Number);
  const months = ['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec'];
  return `${day} ${months[month - 1]} ${year}`;
}

/** "03:00:00" → "03:00". */
export function clock(time: string): string {
  return time.slice(0, 5);
}

/** 12345 → "12,345", as the Blazor page wrote it. */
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
