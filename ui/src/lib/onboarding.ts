// The getting-started page (REQ-036): the setup checks from /api/health, the first ticket from
// /api/overview, and whether the overview still shows its notice.
import { clock, tally, utcMinute } from './format.ts';
import type { KeyValueStore } from './review-marks.ts';
import type { Health, Overview } from './types.ts';

/**
 * A line of text in which identifiers and times are code (DESIGN.md "Mono Means Machine"). The page
 * draws `{ code }` parts in `<code>`, never as HTML (REQ-020 AC3).
 */
export type Line = (string | { code: string })[];

/** done: works; todo: not yet (no sync so far); problem: needs a fix before the night. */
export type CheckState = 'done' | 'todo' | 'problem';

/** One check of the setup: its state, what the page writes beside it, and how to fix it when it is not done. */
export interface SetupCheck {
  name: string;
  state: CheckState;
  detail: Line;
  fix: Line | null;
}

/** Readable names of the executors (REQ-014); an unknown one keeps its id. */
const EXECUTOR_NAMES: Readonly<Record<string, string>> = {
  fake: 'the demo agent',
  'copilot-sdk': 'Copilot on this machine',
  claude: 'Claude on this machine',
  'build-agent': 'the build agent on the build server'
};

export function executorName(id: string): string {
  return EXECUTOR_NAMES[id] ?? id;
}

/**
 * The line under "Setup" that names the mode (REQ-036 AC2). A desktop backend in demo mode points to
 * the app's first-run wizard, which switches it to real mode (REQ-017 AC5): inside the app to the
 * page's "Switch to real mode" button (AC5.6), in a browser to the app's tray menu.
 */
export function modeLine(health: Health, inApp = false): Line {
  if (health.mode !== 'Demo') {
    return [`${health.mode} mode: the factory works on ${health.jira}, ${health.sourceControl} and ${health.buildServer}.`];
  }
  const line: Line = ['Demo mode: Jira, source control and the build server are in-memory fakes. Nothing leaves this machine.'];
  if (health.hosting !== 'Desktop') return line;
  return inApp
    ? [...line, ' To work on your real Jira, repository and build server, switch to real mode.']
    : [...line, ' To work on your real Jira, repository and build server, choose ', { code: 'Set up…' }, " in the app's tray menu."];
}

/** The four checks of the setup (REQ-036 AC2), in the order the page lists them. */
export function setupChecks(health: Health): SetupCheck[] {
  const sync = health.ticketSync;
  const night = health.night;
  const github = health.issueTracker === 'GitHubIssues';
  const executors = health.executors.map(executorName);
  return [
    {
      name: github ? 'Tickets from GitHub Issues' : 'Tickets from Jira',
      state: sync === null ? 'todo' : sync.error === null ? 'done' : 'problem',
      detail:
        sync === null
          ? ['Not synced yet']
          : sync.error === null
            ? [`${tally(sync.tickets ?? 0, 'ticket', 'tickets')} at `, { code: `${utcMinute(sync.at)} UTC` }]
            : ['Failed at ', { code: `${utcMinute(sync.at)} UTC` }, `: ${sync.error}`],
      fix:
        sync === null
          ? ['Tickets are synced when the backend starts and every minute after (REQ-031 AC7).']
          : sync.error === null
            ? null
            : github
              ? // The GitHub CLI's sign-in stands in for a stored token (REQ-039 AC8, ADR-0056).
                ['Check the GitHub address, then sign in with ', { code: 'gh auth login' }, ' or store a token (', { code: 'secrets set github-token' }, ') and restart the backend.']
              : ['Check the Jira address and its token (', { code: 'secrets set jira-token' }, '), then restart the backend.']
    },
    {
      name: 'Factory configuration',
      state: health.configValid ? 'done' : 'problem',
      detail: health.configValid
        ? ['Valid at commit ', { code: health.configCommit?.slice(0, 12) ?? 'unknown' }]
        : [`${tally(health.configProblems.length, 'problem', 'problems')} in `, { code: health.configDirectory }],
      fix: health.configValid ? null : ['Fix the problems Health & settings lists, then commit the fix.']
    },
    {
      name: 'Agent',
      state: executors.length > 0 ? 'done' : 'problem',
      detail: executors.length > 0 ? [`Runs with ${executors.join(', ')}`] : ['No executor is enabled'],
      fix: executors.length > 0 ? null : ['Enable the Copilot or the Claude executor under ', { code: 'Factory:Executors' }, ', then restart the backend.']
    },
    {
      name: 'Night window',
      state: night ? 'done' : 'problem',
      detail: night
        ? [{ code: `${clock(night.start)}–${clock(night.end)}` }, `, at most ${night.maxRunsPerNight} runs, ${night.maxParallelRuns} in parallel`]
        : ['No night window'],
      fix: night ? null : ['Add a ', { code: 'night' }, ' budget to ', { code: 'factory/budgets.yaml' }, ' and commit it.']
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
  3: 'The runs work unattended; read how each one stopped and what its checks found.',
  4: 'Go through the pull requests by risk and decide which findings to post.'
};

/** When a stage has something for a person, for a stage that has nothing yet. */
const STAGE_OPENS: Readonly<Record<number, string>> = {
  1: 'Opens when Jira has a ticket for the factory.',
  2: 'Opens when a spec is approved.',
  3: 'Opens when runs are started.',
  4: 'Opens when a run has opened a pull request.'
};

/** One stage of "Your first ticket" (REQ-036 AC3). */
export interface FirstTicketStep {
  stage: number;
  numeral: string;
  name: string;
  task: string;
  /** Where the ticket is now: the first stage that has something for a person. */
  current: boolean;
  /** The route and label of the step's button; null while the stage has nothing for a person. */
  link: { page: string; action: string } | null;
  /** Why the stage has no button yet. */
  opens: string | null;
}

/**
 * The four stages in workflow order, as the navigation names them. A stage with open items links to
 * its page, stage I to the first ticket waiting to be refined; the first of them is the current one.
 * A stage with nothing open says when it opens. With nothing open anywhere, stage I is current and
 * links to the refinement list.
 */
export function firstTicketSteps(overview: Overview, stagePage: (stage: number) => string): FirstTicketStep[] {
  // A single waiting ticket has its own item; several fold into one that names the first (REQ-016 AC2).
  const first = overview.items.find((i) => (i.kind === 'Refine' || i.kind === 'ChooseTicket') && i.ticketKey !== null);
  const stages = [...overview.stages].sort((a, b) => a.stage - b.stage);
  const current = stages.find((s) => s.count > 0)?.stage ?? stages[0]?.stage;
  return stages.map((s) => {
    const open = s.count > 0 || s.stage === current;
    const link = !open
      ? null
      : s.stage === 1 && first
        ? { page: `refinement/${first.ticketKey}`, action: `Refine ${first.ticketKey}` }
        : { page: stagePage(s.stage), action: `Open ${s.name}` };
    return {
      stage: s.stage,
      numeral: s.numeral,
      name: s.name,
      task: STAGE_TASKS[s.stage] ?? '',
      current: s.stage === current,
      link,
      opens: open ? null : (STAGE_OPENS[s.stage] ?? null)
    };
  });
}

const HIDDEN_KEY = 'factory.start.hidden';

/** Whether the person hid the overview's getting-started notice in this browser (REQ-036 AC4). */
export function noticeHidden(store: KeyValueStore): boolean {
  return store.getItem(HIDDEN_KEY) === 'true';
}

export function hideNotice(store: KeyValueStore): void {
  store.setItem(HIDDEN_KEY, 'true');
}
