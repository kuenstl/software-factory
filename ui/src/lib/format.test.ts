import { describe, expect, it } from 'vitest';
import { countRuns, nightName, refinementName, runStateClass, scenarioScore, tally, testResult, utcMinute } from './format';
import type { ReportRow, RunStatus } from './types';

function row(status: RunStatus, extra: Partial<ReportRow> = {}): ReportRow {
  return {
    run: { id: 1, ticketKey: 'ACME-101', runType: 'implement', promptVersion: 'v1', executor: 'Fake', status, startsNow: false, abTest: false },
    failureCategory: null,
    scenariosPassed: null,
    scenariosTotal: null,
    verified: false,
    testsPassed: 0,
    testsFailed: 0,
    tokens: null,
    pullRequestId: null,
    branch: null,
    guardFindings: [],
    scenarioFailures: [],
    ...extra
  };
}

describe('format', () => {
  it('tally_WhenOneOrMany_ShouldPickTheWord', () => {
    expect(tally(1, 'ticket', 'tickets')).toBe('1 ticket');
    expect(tally(4, 'ticket', 'tickets')).toBe('4 tickets');
  });

  it('refinementName_WhenNotStarted_ShouldSayNotRefined', () => {
    expect(refinementName(null)).toBe('Not refined');
    expect(refinementName('Approved')).toBe('Approved');
  });

  it('runStateClass_WhenTheRunFailed_ShouldBeBad', () => {
    expect(runStateClass('Succeeded')).toBe('filled');
    expect(runStateClass('Rejected')).toBe('bad');
    expect(runStateClass('Planned')).toBe('');
  });

  it('utcMinute_WhenGivenAnOffset_ShouldWriteUtc', () => {
    expect(utcMinute('2026-12-07T04:05:59+01:00')).toBe('2026-12-07 03:05');
  });

  it('nightName_WhenGivenADate_ShouldWriteDayMonthYear', () => {
    expect(nightName('2026-12-07')).toBe('7 Dec 2026');
  });

  it('scenarioScore_WhenTheRunHasNoScore_ShouldBeADash', () => {
    expect(scenarioScore(row('Failed'))).toBe('–');
    expect(scenarioScore(row('Succeeded', { scenariosPassed: 4, scenariosTotal: 5 }))).toBe('4 of 5');
  });

  it('testResult_WhenNotVerified_ShouldBeADash', () => {
    expect(testResult(row('Failed'))).toBe('–');
    expect(testResult(row('Succeeded', { verified: true, testsPassed: 12, testsFailed: 0 }))).toBe('12 passed, 0 failed');
  });

  it('countRuns_WhenGivenSeveralStatuses_ShouldCountEach', () => {
    const rows = [row('Planned'), row('Running'), row('Succeeded')];
    expect(countRuns(rows, 'Planned', 'Running')).toBe(2);
  });
});
