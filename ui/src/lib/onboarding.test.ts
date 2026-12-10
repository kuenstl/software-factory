import { describe, expect, it } from 'vitest';
import { firstTicketSteps, hideNotice, noticeHidden, setupChecks, stateClass, stateWord } from './onboarding';
import { stagePage } from './routes';
import type { Health, Overview } from './types';

function health(change: Partial<Health> = {}): Health {
  return {
    mode: 'Demo',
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

describe('setupChecks', () => {
  it('setupChecks_WhenTheSetupWorks_ShouldMarkEveryCheckDone', () => {
    const checks = setupChecks(health());
    expect(checks.map((c) => c.name)).toEqual(['Tickets from Jira', 'Factory configuration', 'Agent', 'Night window']);
    expect(checks.every((c) => c.state === 'done')).toBe(true);
    expect(checks.map((c) => c.detail)).toEqual([
      '8 tickets at 2026-12-10 07:30 UTC',
      'Valid at commit abc1234',
      'Runs with fake',
      '22:00–06:00, at most 8 runs, 2 in parallel'
    ]);
  });

  it('setupChecks_WhenTheSyncFailed_ShouldShowAProblemWithTheError', () => {
    const [sync] = setupChecks(health({ ticketSync: { at: '2026-12-10T07:30:00Z', tickets: null, error: 'Jira answered 401' } }));
    expect(sync.state).toBe('problem');
    expect(sync.detail).toContain('Jira answered 401');
  });

  it('setupChecks_WhenNothingWasSyncedYet_ShouldShowNotYet', () => {
    const [sync] = setupChecks(health({ ticketSync: null }));
    expect(sync.state).toBe('todo');
    expect(sync.detail).toBe('Not synced yet');
  });

  it('setupChecks_WhenTheConfigurationIsBroken_ShouldCountItsProblems', () => {
    const checks = setupChecks(health({ configValid: false, configProblems: ['a', 'b'], night: null, executors: [] }));
    expect(checks.slice(1).map((c) => c.state)).toEqual(['problem', 'problem', 'problem']);
    expect(checks[1].detail).toBe('2 problems in factory');
    expect(checks[2].detail).toBe('No executor is enabled');
  });
});

describe('stateWord and stateClass', () => {
  it('stateWord_WhenGivenEachState_ShouldPairADotWithAWord', () => {
    expect(['done', 'todo', 'problem'].map((s) => stateWord(s as never))).toEqual(['Done', 'Not yet', 'Problem']);
    expect(['done', 'todo', 'problem'].map((s) => stateClass(s as never))).toEqual(['filled', '', 'bad']);
  });
});

describe('firstTicketSteps', () => {
  it('firstTicketSteps_WhenATicketWaits_ShouldStartWithItInWorkflowOrder', () => {
    const steps = firstTicketSteps(overview, stagePage);
    expect(steps.map((s) => s.numeral)).toEqual(['I', 'II', 'III', 'IV']);
    expect(steps.map((s) => s.page)).toEqual(['refinement/ACME-101', 'plan', 'morning-report', 'review']);
    expect(steps.map((s) => s.action)).toEqual(['Refine ACME-101', 'Open Plan', 'Open Implementation', 'Open Review']);
    expect(steps.every((s) => s.task.length > 0)).toBe(true);
  });

  it('firstTicketSteps_WhenNoTicketWaits_ShouldLinkTheRefinePage', () => {
    const [refine] = firstTicketSteps({ ...overview, items: [] }, stagePage);
    expect(refine.page).toBe('refinement');
    expect(refine.action).toBe('Open Refine');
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
