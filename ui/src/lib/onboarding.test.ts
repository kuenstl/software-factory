import { describe, expect, it } from 'vitest';
import { executorName, firstTicketSteps, hideNotice, modeLine, noticeHidden, setupChecks, stateClass, stateWord, type Line } from './onboarding';
import { stagePage } from './routes';
import type { Health, Overview } from './types';

function health(change: Partial<Health> = {}): Health {
  return {
    mode: 'Demo',
    hosting: 'Laptop',
    issueTracker: 'Jira',
    jira: 'InMemoryIssueTracker (project ACME)',
    sourceControl: 'InMemorySourceControl (ACME/thermostat)',
    buildServer: 'InMemoryBuildServer',
    executors: ['fake'],
    configDirectory: 'factory',
    configCommit: 'abc1234',
    configValid: true,
    configProblems: [],
    runTypes: ['implement-ticket'],
    night: { start: '22:00:00', end: '06:00:00', maxRunsPerNight: 8, maxParallelRuns: 2 },
    ticketSync: { at: '2026-12-10T07:30:00Z', tickets: 8, error: null },
    ...change
  };
}

const overview: Overview = {
  items: [
    { kind: 'FixConfiguration', stage: null, stageNumeral: '!', subject: 'factory/', detail: 'x', action: 'Fix', ticketKey: null, runId: null, page: 'health' },
    { kind: 'Refine', stage: 1, stageNumeral: 'I', subject: 'ACME-101', detail: 'x', action: 'Refine', ticketKey: 'ACME-101', runId: null, page: 'refinement/ACME-101' },
    { kind: 'Refine', stage: 1, stageNumeral: 'I', subject: 'ACME-102', detail: 'x', action: 'Refine', ticketKey: 'ACME-102', runId: null, page: 'refinement/ACME-102' }
  ],
  stages: [
    { stage: 3, numeral: 'III', name: 'Implementation', count: 0 },
    { stage: 1, numeral: 'I', name: 'Refine', count: 2 },
    { stage: 4, numeral: 'IV', name: 'Review', count: 0 },
    { stage: 2, numeral: 'II', name: 'Plan', count: 0 }
  ],
  tickets: []
};

/** A line as the page reads it, with code parts in backticks. */
const text = (line: Line | null) => line?.map((p) => (typeof p === 'string' ? p : `\`${p.code}\``)).join('') ?? null;

describe('setupChecks', () => {
  it('setupChecks_WhenTheSetupWorks_ShouldMarkEveryCheckDoneWithoutAFix', () => {
    const checks = setupChecks(health());
    expect(checks.map((c) => c.name)).toEqual(['Tickets from Jira', 'Factory configuration', 'Agent', 'Night window']);
    expect(checks.every((c) => c.state === 'done' && c.fix === null)).toBe(true);
    expect(checks.map((c) => text(c.detail))).toEqual([
      '8 tickets at `2026-12-10 07:30 UTC`',
      'Valid at commit `abc1234`',
      'Runs with the demo agent',
      '`22:00–06:00`, at most 8 runs, 2 in parallel'
    ]);
  });

  it('setupChecks_WhenTheCommitIsLong_ShouldShowItsFirstTwelveCharacters', () => {
    expect(text(setupChecks(health({ configCommit: '856c007367ad3fa146594e9c' }))[1].detail)).toBe('Valid at commit `856c007367ad`');
  });

  it('setupChecks_WhenTheSyncFailed_ShouldShowTheErrorAndHowToFixIt', () => {
    const [sync] = setupChecks(health({ ticketSync: { at: '2026-12-10T07:30:00Z', tickets: null, error: 'Jira answered 401' } }));
    expect(sync.state).toBe('problem');
    expect(text(sync.detail)).toBe('Failed at `2026-12-10 07:30 UTC`: Jira answered 401');
    expect(text(sync.fix)).toContain('`secrets set jira-token`');
  });

  it('setupChecks_WhenGitHubIssuesIsTheTrackerAndTheSyncFailed_ShouldNameGitHubAndItsToken', () => {
    const [sync] = setupChecks(health({ issueTracker: 'GitHubIssues', ticketSync: { at: '2026-12-10T07:30:00Z', tickets: null, error: 'GitHub Issues answered 401' } }));
    expect(sync.name).toBe('Tickets from GitHub Issues');
    expect(text(sync.fix)).toContain('`secrets set github-token`');
  });

  it('setupChecks_WhenGitHubIssuesIsTheTrackerAndTheSyncFailed_ShouldOfferTheGitHubCliSignIn', () => {
    // REQ-039 AC8: the GitHub CLI's sign-in will do instead of a stored token.
    const [sync] = setupChecks(health({ issueTracker: 'GitHubIssues', ticketSync: { at: '2026-12-10T07:30:00Z', tickets: null, error: "Secret 'github-token' is not configured" } }));
    expect(text(sync.fix)).toContain('`gh auth login`');
  });

  it('setupChecks_WhenNothingWasSyncedYet_ShouldShowNotYetAndWhenItSyncs', () => {
    const [sync] = setupChecks(health({ ticketSync: null }));
    expect(sync.state).toBe('todo');
    expect(text(sync.detail)).toBe('Not synced yet');
    expect(text(sync.fix)).toContain('every minute');
  });

  it('setupChecks_WhenTheConfigurationIsBroken_ShouldNameAFixForEachCheck', () => {
    const checks = setupChecks(health({ configValid: false, configProblems: ['a', 'b'], night: null, executors: [] }));
    expect(checks.slice(1).map((c) => c.state)).toEqual(['problem', 'problem', 'problem']);
    expect(text(checks[1].detail)).toBe('2 problems in `factory`');
    expect(text(checks[1].fix)).toBe('Fix the problems Health & settings lists, then commit the fix.');
    expect(text(checks[2].fix)).toContain('`Factory:Executors`');
    expect(text(checks[3].fix)).toContain('`factory/budgets.yaml`');
  });
});

describe('modeLine', () => {
  it('modeLine_WhenDemoOnADesktopBackend_ShouldPointToTheSetUpWizard', () => {
    expect(text(modeLine(health({ hosting: 'Desktop' })))).toBe(
      "Demo mode: Jira, source control and the build server are in-memory fakes. Nothing leaves this machine. To work on your real Jira, repository and build server, choose `Set up…` in the app's tray menu."
    );
  });

  it('modeLine_WhenDemoInsideTheDesktopApp_ShouldPointToSwitchToRealMode', () => {
    const line = text(modeLine(health({ hosting: 'Desktop' }), true));
    expect(line).toContain('switch to real mode');
    expect(line).not.toContain('tray');
  });

  it('modeLine_WhenDemoWithoutTheDesktopApp_ShouldNotMentionTheTray', () => {
    expect(text(modeLine(health()))).not.toContain('tray');
  });

  it('modeLine_WhenProduction_ShouldNameTheRealSystems', () => {
    expect(text(modeLine(health({ mode: 'Production', jira: 'JiraClient (project SHOP)', sourceControl: 'GitHubClient (acme/shop)', buildServer: 'GitHubActionsClient' })))).toBe(
      'Production mode: the factory works on JiraClient (project SHOP), GitHubClient (acme/shop) and GitHubActionsClient.'
    );
  });
});

describe('executorName', () => {
  it('executorName_WhenTheIdIsKnown_ShouldBeReadable', () => {
    expect(['fake', 'copilot-sdk', 'claude', 'build-agent', 'other'].map(executorName)).toEqual([
      'the demo agent', 'Copilot on this machine', 'Claude on this machine', 'the build agent on the build server', 'other'
    ]);
  });
});

describe('stateWord and stateClass', () => {
  it('stateWord_WhenGivenEachState_ShouldPairADotWithAWord', () => {
    expect(['done', 'todo', 'problem'].map((s) => stateWord(s as never))).toEqual(['Done', 'Not yet', 'Problem']);
    expect(['done', 'todo', 'problem'].map((s) => stateClass(s as never))).toEqual(['filled', '', 'bad']);
  });
});

describe('firstTicketSteps', () => {
  it('firstTicketSteps_WhenATicketWaitsToBeRefined_ShouldMakeStageICurrentAndTheRestLater', () => {
    const steps = firstTicketSteps(overview, stagePage);
    expect(steps.map((s) => s.numeral)).toEqual(['I', 'II', 'III', 'IV']);
    expect(steps.map((s) => s.current)).toEqual([true, false, false, false]);
    expect(steps[0].link).toEqual({ page: 'refinement/ACME-101', action: 'Refine ACME-101' });
    expect(steps.slice(1).map((s) => s.link)).toEqual([null, null, null]);
    expect(steps.slice(1).map((s) => s.opens)).toEqual([
      'Opens when a spec is approved.', 'Opens when runs are started.', 'Opens when a run has opened a pull request.'
    ]);
    expect(steps.every((s) => s.task.length > 0)).toBe(true);
  });

  it('firstTicketSteps_WhenSeveralTicketsAreFolded_ShouldLinkTheFirstOfThem', () => {
    const folded = { kind: 'ChooseTicket' as const, stage: 1, stageNumeral: 'I', subject: '8 tickets', detail: '', action: 'Choose one', ticketKey: 'ACME-101', runId: null, page: 'refinement' };
    const steps = firstTicketSteps({ ...overview, items: [folded] }, stagePage);
    expect(steps[0].link).toEqual({ page: 'refinement/ACME-101', action: 'Refine ACME-101' });
  });

  it('firstTicketSteps_WhenTheTicketIsFurther_ShouldMakeTheFirstStageWithItemsCurrent', () => {
    const stages = overview.stages.map((s) => ({ ...s, count: s.stage === 3 || s.stage === 4 ? 1 : 0 }));
    const steps = firstTicketSteps({ ...overview, items: [], stages }, stagePage);
    expect(steps.map((s) => s.current)).toEqual([false, false, true, false]);
    expect(steps.map((s) => s.link?.page ?? null)).toEqual([null, null, 'implementation', 'review']);
    expect(steps[3].link?.action).toBe('Open Review');
  });

  it('firstTicketSteps_WhenNothingIsOpen_ShouldLinkTheRefinePage', () => {
    const steps = firstTicketSteps({ ...overview, items: [], stages: overview.stages.map((s) => ({ ...s, count: 0 })) }, stagePage);
    expect(steps[0].current).toBe(true);
    expect(steps[0].link).toEqual({ page: 'refinement', action: 'Open Refine' });
  });
});

describe('the overview notice', () => {
  it('noticeHidden_WhenHidden_ShouldStayHiddenInThisBrowser', () => {
    const memory = new Map<string, string>();
    const store = { getItem: (k: string) => memory.get(k) ?? null, setItem: (k: string, v: string) => void memory.set(k, v) };
    expect(noticeHidden(store)).toBe(false);
    hideNotice(store);
    expect(noticeHidden(store)).toBe(true);
  });
});
