import { describe, expect, it } from 'vitest';
import { findingState, fixOffer, fixState } from './review-fix.ts';
import type { BoardEntry, Finding, ReviewFix, RunStatus } from './types.ts';

const run = (id: number, status: RunStatus) => ({
  id,
  ticketKey: 'ACME-101',
  runType: 'fix-review',
  promptVersion: 'v1',
  executor: 'fake',
  status,
  startsNow: true,
  abTest: false,
  fixOfRunId: 1
});

const entry = (fix: ReviewFix | null): BoardEntry => ({
  pullRequestId: 1,
  title: 't',
  fromBranch: 'factory/ACME-101-1',
  toBranch: 'main',
  review: null,
  findings: [],
  ticketKey: 'ACME-101',
  promptVersion: 'v1',
  night: null,
  fix
});

const finding = (status: Finding['status'], fixRunId: number | null = null): Finding => ({
  id: 1,
  hunkIndex: 0,
  filePath: 'a.cs',
  line: 3,
  severity: 'Major',
  reason: 'r',
  category: 'bug risk',
  status,
  confidence: 'High',
  fixRunId
});

describe('fixOffer', () => {
  it('fixOffer_WhenTheConfigurationOffersNoFix_ShouldShowNoButton', () => {
    expect(fixOffer(entry(null)).button).toBeNull();
  });

  it('fixOffer_WhenFindingsAreLeftAndNothingRuns_ShouldOfferAnEnabledButton', () => {
    const offer = fixOffer(entry({ leftToFix: 2, refusal: null, latest: null }));

    expect(offer).toEqual({ button: 'Fix 2 accepted findings', enabled: true, refusal: null, latest: null, forPeople: null });
  });

  it('fixOffer_WhenFindingsAreAboutTheAcceptanceFiles_ShouldLeaveThemToAPerson', () => {
    // REQ-nj7d AC10: the factory's feature files and step definitions grade the runs; a fix does not take their findings.
    const offer = fixOffer(entry({ leftToFix: 1, refusal: null, latest: null, onAcceptanceFiles: 2 }));

    expect(offer.button).toBe('Fix 1 accepted finding');
    expect(offer.forPeople).toBe("2 accepted findings are about the factory's acceptance files, which grade the runs: a review fix leaves them to you.");
  });

  it('fixOffer_WhenOnlyAcceptanceFileFindingsAreLeft_ShouldShowNoButtonButTheNote', () => {
    const offer = fixOffer(entry({ leftToFix: 0, refusal: "Every accepted finding of pull request #1 is about the factory's acceptance files", latest: null, onAcceptanceFiles: 1 }));

    expect(offer.button).toBeNull();
    expect(offer.forPeople).toBe("1 accepted finding is about the factory's acceptance files, which grade the runs: a review fix leaves it to you.");
  });

  it('fixOffer_WhenAFixRuns_ShouldSwitchTheButtonOffAndNameTheRun', () => {
    const offer = fixOffer(entry({ leftToFix: 1, refusal: 'Review fix run 5 of pull request #1 is still running', latest: run(5, 'Running') }));

    expect(offer.button).toBe('Fix 1 accepted finding');
    expect(offer.enabled).toBe(false);
    expect(offer.latest).toEqual({ runId: 5, state: 'running' });
  });

  it('fixOffer_WhenTheFixPushedAndNothingIsLeft_ShouldShowOnlyTheRun', () => {
    const offer = fixOffer(entry({ leftToFix: 0, refusal: 'nothing left', latest: run(5, 'Succeeded') }));

    expect(offer.button).toBeNull();
    expect(offer.latest).toEqual({ runId: 5, state: 'pushed' });
  });
});

describe('fixState', () => {
  it.each([
    ['Planned', 'planned'],
    ['Running', 'running'],
    ['Succeeded', 'pushed'],
    ['Failed', 'failed'],
    ['Rejected', 'failed'],
    ['Cancelled', 'cancelled']
  ] as const)('fixState_WhenTheRunIs%s_ShouldSay%s', (status, word) => {
    expect(fixState(status)).toBe(word);
  });
});

describe('findingState', () => {
  it('findingState_WhenAFixPushed_ShouldNameTheRun', () => {
    expect(findingState(finding('Fixed', 7))).toBe('Fix pushed in run 7');
  });

  it('findingState_WhenAccepted_ShouldSayItWillBePosted', () => {
    expect(findingState(finding('Accepted'))).toBe('Will be posted');
  });

  it('findingState_WhenAPostedFindingWasTakenByAFix_ShouldNameTheRun', () => {
    expect(findingState(finding('Posted', 7))).toBe('Posted, fix run 7');
    expect(findingState(finding('Posted'))).toBe('Posted');
  });

  it('findingState_WhenDismissed_ShouldSayDismissed', () => {
    expect(findingState(finding('Dismissed'))).toBe('Dismissed');
  });
});
