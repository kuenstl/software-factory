// The getting-started page (REQ-035): the setup checks from /api/health, the first ticket from
// /api/overview, and whether the overview still shows its notice.
import { clock, tally, ticketSyncText } from './format.ts';
import type { KeyValueStore } from './review-marks.ts';
import type { Health, Overview } from './types.ts';

/** done: works; todo: not yet (no sync so far); problem: needs a fix before the night. */
export type CheckState = 'done' | 'todo' | 'problem';

/** One check of the setup, with what the page writes beside its state. */
export interface SetupCheck {
  name: string;
  state: CheckState;
  detail: string;
}

/** The four checks of the setup (REQ-035 AC2), in the order the page lists them. */
export function setupChecks(health: Health): SetupCheck[] {
  const sync = health.ticketSync;
  const night = health.night;
  return [
    {
      name: 'Tickets from Jira',
      state: sync === null ? 'todo' : sync.error === null ? 'done' : 'problem',
      detail: ticketSyncText(sync)
    },
    {
      name: 'Factory configuration',
      state: health.configValid ? 'done' : 'problem',
      detail: health.configValid
        ? `Valid at commit ${health.configCommit?.slice(0, 12) ?? 'unknown'}`
        : `${tally(health.configProblems.length, 'problem', 'problems')} in ${health.configDirectory}`
    },
    {
      name: 'Agent',
      state: health.executors.length > 0 ? 'done' : 'problem',
      detail: health.executors.length > 0 ? `Runs with ${health.executors.join(', ')}` : 'No executor is enabled'
    },
    {
      name: 'Night window',
      state: night ? 'done' : 'problem',
      detail: night
        ? `${clock(night.start)}–${clock(night.end)}, at most ${night.maxRunsPerNight} runs, ${night.maxParallelRuns} in parallel`
        : 'No night window: the configuration has no night budget'
    }
  ];
}

/** The word beside a check's dot; colour is never the only signal (DESIGN.md State Indicator). */
export function stateWord(state: CheckState): string {
  return state === 'done' ? 'Done' : state === 'problem' ? 'Problem' : 'Not yet';
}

/** The CSS class of a check's dot (app.css `.state`). */
export function stateClass(state: CheckState): string {
  return state === 'done' ? 'filled' : state === 'problem' ? 'bad' : '';
}

/** What a person does in each stage, by the API's stage number (Factory.Core Stage: Refine = 1). */
const STAGE_TASKS: Readonly<Record<number, string>> = {
  1: 'Answer the agent’s questions about a ticket until its spec and hidden scenarios are approved.',
  2: 'Read the plan the agent researched, check its tasks and risks, approve it and start runs.',
  3: 'The runs work unattended overnight; in the morning, read what ran, what failed and why.',
  4: 'Go through the pull requests by risk and decide which findings to post.'
};

/** One stage of "Your first ticket" (REQ-035 AC3). */
export interface FirstTicketStep {
  stage: number;
  numeral: string;
  name: string;
  task: string;
  /** The route the step links to, e.g. `refinement/ACME-101`. */
  page: string;
  action: string;
}

/**
 * The four stages in workflow order, as the navigation names them. Stage I goes to the first
 * ticket waiting to be refined when there is one; every other stage to its page.
 */
export function firstTicketSteps(overview: Overview, stagePage: (stage: number) => string): FirstTicketStep[] {
  const first = overview.items.find((i) => i.kind === 'Refine' && i.ticketKey !== null);
  return [...overview.stages]
    .sort((a, b) => a.stage - b.stage)
    .map((s) => ({
      stage: s.stage,
      numeral: s.numeral,
      name: s.name,
      task: STAGE_TASKS[s.stage] ?? '',
      page: s.stage === 1 && first ? first.page : stagePage(s.stage),
      action: s.stage === 1 && first ? `Refine ${first.ticketKey}` : `Open ${s.name}`
    }));
}

const HIDDEN_KEY = 'factory.start.hidden';

/** Whether the person hid the overview's getting-started notice in this browser (REQ-035 AC4). */
export function noticeHidden(store: KeyValueStore): boolean {
  return store.getItem(HIDDEN_KEY) === 'true';
}

export function hideNotice(store: KeyValueStore): void {
  store.setItem(HIDDEN_KEY, 'true');
}
