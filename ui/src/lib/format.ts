import type { CodeResearch, Hunk, PlanRow, Ratio, RefinementState, RefinementStep, ReportRow, RunStatus, ScenarioCheckOutcome, ScenarioCheckRun, TicketSyncStatus } from './types';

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

/** A run's checks that failed, in words: "1 hidden scenario failed · 2 patch guard findings"; empty when none did (REQ-006 AC4). */
export function runProblems(row: ReportRow): string {
  const parts: string[] = [];
  if (row.scenarioFailures.length > 0) {
    parts.push(`${row.scenarioFailures.length} hidden ${row.scenarioFailures.length === 1 ? 'scenario' : 'scenarios'} failed`);
  }
  if (row.guardFindings.length > 0) {
    parts.push(plural(row.guardFindings.length, 'patch guard finding'));
  }
  if (row.mutationFlag) {
    parts.push('mutation score below threshold');
  }
  return parts.join(' · ');
}

/** "1 file outside the plan", "2 files outside the plan"; empty when the patch stayed inside its plan (REQ-006 AC8). */
export function outsidePlan(row: ReportRow): string {
  const count = row.unplannedFiles.length;
  return count === 0 ? '' : `${count} ${count === 1 ? 'file' : 'files'} outside the plan`;
}

/** "timed out" → "Timed out"; empty stays empty. */
export function sentenceCase(text: string): string {
  return text.length === 0 ? text : text[0].toUpperCase() + text.slice(1);
}

/**
 * One line of a run's trajectory (JSON lines, REQ-006 AC9) as text: `kind: text` for the agent's
 * entries, the tool and its command or path for a tool request (with the reason when it was denied),
 * the total for a usage entry, the step for the orchestrator's notes, and the line itself for anything else.
 */
export function trajectoryLine(line: string): string {
  try {
    const entry: unknown = JSON.parse(line);
    if (entry !== null && typeof entry === 'object') {
      const { kind, text, step, tool, command, path, allowed, reason, total } = entry as Record<string, unknown>;
      if (typeof kind === 'string' && typeof text === 'string') {
        return text.length === 0 ? kind : `${kind}: ${text}`;
      }
      if (kind === 'tool' && typeof tool === 'string') {
        const target = typeof command === 'string' && command ? command : typeof path === 'string' && path ? path : '';
        const denied = allowed === false ? ` (denied${typeof reason === 'string' && reason ? `: ${reason}` : ''})` : '';
        return `tool ${tool}${target ? `: ${target}` : ''}${denied}`;
      }
      if (kind === 'usage' && typeof total === 'number') {
        return `usage: ${thousands(total)} tokens so far`;
      }
      if (typeof step === 'string') {
        return step;
      }
    }
  } catch {
    // Not JSON: shown as it is.
  }
  return line;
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

/** "10 of 12 killed (83%)", or "–" when no mutant was counted (REQ-bgg8 AC5); rounded down, as the run report does. */
export function mutationScore(row: ReportRow): string {
  if (!row.mutantsCounted) {
    return '–';
  }
  const killed = row.mutantsKilled ?? 0;
  return `${killed} of ${row.mutantsCounted} killed (${Math.floor((100 * killed) / row.mutantsCounted)}%)`;
}

/** "12 passed, 0 failed", or "–" when the run was not verified. */
export function testResult(row: ReportRow): string {
  return row.verified ? `${row.testsPassed} passed, ${row.testsFailed} failed` : '–';
}

/** How many runs of the list have a status. */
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
export function planLabel(row: Pick<PlanRow, 'state' | 'checksMet' | 'checks' | 'writing'>): string {
  // A write in progress is not lost when its page is left: the list says so (REQ-034 AC12).
  if (row.writing) {
    return row.writing.again ? 'Writing again…' : 'Writing…';
  }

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
export function planAction(row: Pick<PlanRow, 'state' | 'writing'>): string {
  if (row.writing) {
    return 'View progress';
  }

  switch (row.state) {
    case null:
      return 'Write plan';
    case 'Drafted':
      return 'Review plan';
    default:
      return 'View';
  }
}

/** The steps of the refinement conversation, in order; Done is after the last. The Plan station finds the files (ADR-0048). */
export const REFINEMENT_STEPS: readonly RefinementStep[] = ['Idea', 'Why', 'Rules', 'Examples'];

/** The name of a refinement step. */
export function stepName(step: RefinementStep): string {
  return step === 'Why' ? 'Why it matters' : step;
}

/** Whether the conversation is past `step`. */
export function stepDone(current: RefinementStep, step: RefinementStep): boolean {
  // 'Plan' is only where a refinement saved before ADR-0048 may stand: after the examples.
  const order = [...REFINEMENT_STEPS, 'Plan', 'Done'];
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

/** A rate as "80%", or "–" without a base: nothing to rate is not 0% (REQ-035 AC7). */
export function percent(ratio: Ratio): string {
  return ratio.of === 0 ? '–' : `${Math.round((ratio.count * 100) / ratio.of)}%`;
}

/** A rate's count and base, "4 of 5" (REQ-035 AC7). */
export function ratioText(ratio: Ratio): string {
  return `${ratio.count} of ${ratio.of}`;
}

/** What a hidden scenario did on today's code, in words (REQ-002 AC22, ADR-0050, ADR-0081). */
export function checkResultText(outcome: ScenarioCheckOutcome, refactoring: boolean): string {
  switch (outcome.result) {
    case 'fails':
      return refactoring ? 'fails today: does not describe today’s behaviour' : 'fails today';
    case 'unbound':
      return 'checks nothing yet: a step has no binding';
    case 'needs-seam':
      return refactoring ? 'needs the code seam: a refactoring adds no code' : 'fails today: needs the code seam';
    case 'not-run':
      return 'checks nothing yet: did not run on today’s code';
    default:
      return refactoring ? 'passes today' : 'already passes today: guards existing behaviour';
  }
}

/** That the step writer repaired its steps until they built on today's code (REQ-qj87 AC15). */
export function stepsRepairedText(repairs: number): string {
  return `The factory repaired its step definitions ${repairs === 1 ? 'once' : `${repairs} times`} until they built on today’s code.`;
}

/** The ready check met by running the check against today's code (REQ-002 AC22, ADR-k99k); the approval bar offers the check for it. */
export const SCENARIOS_CHECKED = "The hidden scenarios are checked against today's code";

/** What a check against today's code in progress is doing, as a sentence without the ellipsis (REQ-002 AC35). */
export function checkStepText(run: ScenarioCheckRun): string {
  switch (run.step) {
    case 'Waiting':
      return 'Waiting for another check to finish';
    case 'Steps':
      return 'Step 1 of 2: Writing the step definitions';
    case 'Scenarios':
      return run.commit ? `Step 2 of 2: Running the hidden scenarios on ${run.commit.slice(0, 10)}` : 'Step 2 of 2: Running the hidden scenarios';
  }
}

/** Who started a check in progress (REQ-002 AC35): the factory on its own, or a person. */
export function checkStartedBy(run: ScenarioCheckRun): string {
  return run.automatic ? 'started by the factory' : `started by ${run.startedBy}`;
}

/** The ready checks the check against today's code decides (ScenarioChecks in Core). */
const SCENARIO_CHECK_LABELS = [
  SCENARIOS_CHECKED,
  'Every hidden scenario step has a binding',
  "A hidden scenario fails on today's code",
  "Every hidden scenario passes on today's code"
];

/**
 * Where in the draft a ready check that is not met is put right, as the id of its section; null where the
 * draft has no section for it (REQ-002 AC30): the approval bar links there.
 */
export function readyCheckTarget(label: string): string | null {
  if (SCENARIO_CHECK_LABELS.includes(label)) {
    return 'scenario-check';
  }

  if (label === 'Every open question is answered') {
    return 'open-questions';
  }

  return label.startsWith('Every rule ') ? 'rules' : null;
}

/** When the agent read the code and what it means for its questions, in words (REQ-002 AC25, ADR-0073). */
export function researchNote(research: CodeResearch): string {
  const listed = research.existing.length > 0 || research.changes.length > 0;
  if (research.failed) {
    return listed
      ? 'Could not read the code again; these lists are from the start.'
      : 'Could not read the code, so the agent may ask about what is already there.';
  }

  return research.readAt === 'Rules'
    ? 'Read again for the rules.'
    : 'Read at the start; read again for the rules.';
}
