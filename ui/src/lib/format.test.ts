import { describe, expect, it } from 'vitest';
import {
  countRuns,
  lines,
  nightName,
  checkResultText,
  stepsRepairedText,
  outsidePlan,
  percent,
  planAction,
  planLabel,
  plural,
  ratioText,
  readyCheckTarget,
  checkStartedBy,
  checkStepText,
  REFINEMENT_STEPS,
  SCENARIOS_CHECKED,
  refinementAction,
  refinementLabel,
  refinementName,
  mutationScore,
  researchNote,
  runProblems,
  runStateClass,
  scenarioScore,
  sentenceCase,
  stepDone,
  stepName,
  tally,
  testResult,
  trajectoryLine,
  ticketSyncText,
  tierText,
  utcMinute
} from './format';
import type { Hunk, RefinementState, ReportRow, RunStatus, ScenarioCheckOutcome, ScenarioCheckRun } from './types';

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
    unplannedFiles: [],
    changedLines: null,
    mutantsKilled: null,
    mutantsCounted: null,
    mutationFlag: null,
    stopReason: null,
    steps: null,
    duration: null,
    tokenBudget: null,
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

  it('ticketSyncText_WhenSyncedFailedOrNotYet_ShouldSayWhich', () => {
    expect(ticketSyncText({ at: '2026-12-09T07:05:00Z', tickets: 8, error: null })).toBe('8 tickets at 2026-12-09 07:05 UTC');
    expect(ticketSyncText({ at: '2026-12-09T07:05:00Z', tickets: null, error: "Secret 'jira-token' is not configured" })).toBe(
      "Failed at 2026-12-09 07:05 UTC: Secret 'jira-token' is not configured",
    );
    expect(ticketSyncText(null)).toBe('Not synced yet');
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

describe('refinement', () => {
  it('refinementLabel_WhenGivenEachState_ShouldNameIt', () => {
    expect([null, 'Grilling', 'Drafted', 'Approved'].map((s) => refinementLabel(s as RefinementState | null))).toEqual([
      'Not refined',
      'In conversation',
      'Draft ready',
      'Approved'
    ]);
  });

  it('refinementAction_WhenGivenEachState_ShouldOfferTheNextStep', () => {
    expect([null, 'Grilling', 'Drafted', 'Approved'].map((s) => refinementAction(s as RefinementState | null))).toEqual([
      'Refine',
      'Continue',
      'Review draft',
      'View'
    ]);
  });

  it('planLabel_WhenGivenEachState_ShouldSayWhetherThePlanCanBeApproved', () => {
    expect(planLabel({ state: null, checksMet: 0, checks: 5 })).toBe('Not planned');
    expect(planLabel({ state: 'Drafted', checksMet: 3, checks: 5 })).toBe('Draft');
    expect(planLabel({ state: 'Drafted', checksMet: 5, checks: 5 })).toBe('Ready to approve');
    expect(planLabel({ state: 'Approved', checksMet: 5, checks: 5 })).toBe('Approved');
  });

  it('planAction_WhenGivenEachState_ShouldOfferTheNextStep', () => {
    expect(([null, 'Drafted', 'Approved'] as const).map((state) => planAction({ state }))).toEqual(['Write plan', 'Review plan', 'View']);
  });

  it('planLabel_WhenAPlanIsBeingWritten_ShouldSaySoInsteadOfNotPlanned', () => {
    const writing = { step: 'Research' as const, startedAt: '2026-12-12T10:00:00Z', startedBy: 'dev', again: false };
    expect(planLabel({ state: null, checksMet: 0, checks: 5, writing })).toBe('Writing…');
    expect(planLabel({ state: 'Drafted', checksMet: 2, checks: 5, writing: { ...writing, again: true } })).toBe('Writing again…');
    expect(planAction({ state: null, writing })).toBe('View progress');
  });

  it('stepDone_WhenTheConversationIsPastAStep_ShouldBeTrueOnlyForEarlierSteps', () => {
    expect(REFINEMENT_STEPS).toEqual(['Idea', 'Why', 'Rules', 'Examples']);
    expect(REFINEMENT_STEPS.map((s) => stepDone('Rules', s))).toEqual([true, true, false, false]);
    expect(REFINEMENT_STEPS.every((s) => stepDone('Plan', s))).toBe(true);
    expect(REFINEMENT_STEPS.every((s) => stepDone('Done', s))).toBe(true);
  });

  it('stepName_WhenWhy_ShouldSayWhyItMatters', () => {
    expect(stepName('Why')).toBe('Why it matters');
    expect(stepName('Plan')).toBe('Plan');
  });

  it('lines_WhenTheTextHasBlankLinesAndSpaces_ShouldKeepOnlyTrimmedLines', () => {
    expect(lines(' src/A.cs \r\n\n  src/B.cs\n ')).toEqual(['src/A.cs', 'src/B.cs']);
  });
});

describe('review', () => {
  const hunk = (tierSource: string): Hunk => ({
    filePath: 'src/A.cs',
    tier: 'High',
    tierSource,
    signals: [],
    categories: [],
    contextName: '',
    diff: '',
    context: '',
    specSection: ''
  });

  it('tierText_WhenGivenEachSource_ShouldExplainTheTier', () => {
    expect(tierText(hunk('zone: payments.'))).toBe('Risk zone: payments.');
    expect(tierText(hunk('reviewer above zone: touches auth'))).toBe('Raised by the reviewer above the risk zone: touches auth.');
    expect(tierText(hunk('reviewer'))).toBe("Tier from the reviewer's classification.");
    expect(tierText(hunk('size'))).toBe('Tier from the change size.');
  });

  it('plural_WhenOneOrMany_ShouldAddTheS', () => {
    expect(plural(1, 'run')).toBe('1 run');
    expect(plural(0, 'run')).toBe('0 runs');
  });
});

describe('Implementation page helpers (REQ-006 AC8-AC10)', () => {
  it('percent_WhenTheRateHasABase_ShouldRoundToAWholePercent', () => {
    expect(percent({ count: 2, of: 3 })).toBe('67%');
    expect(percent({ count: 0, of: 4 })).toBe('0%');
  });

  it('percent_WhenTheRateHasNoBase_ShouldBeADashNotZero', () => {
    expect(percent({ count: 0, of: 0 })).toBe('–');
  });

  it('ratioText_WhenGivenARate_ShouldNameItsCountAndBase', () => {
    expect(ratioText({ count: 4, of: 5 })).toBe('4 of 5');
  });

  it('sentenceCase_WhenGivenAStopReason_ShouldCapitalizeIt', () => {
    expect(sentenceCase('timed out')).toBe('Timed out');
    expect(sentenceCase('')).toBe('');
  });

  it('trajectoryLine_WhenTheLineIsAnAgentEntry_ShouldShowKindAndText', () => {
    expect(trajectoryLine('{"kind":"error","text":"not logged in"}')).toBe('error: not logged in');
    expect(trajectoryLine('{"kind":"tool-start","text":""}')).toBe('tool-start');
  });

  it('trajectoryLine_WhenTheLineIsAToolRequest_ShouldShowTheToolAndWhatItTouched', () => {
    expect(trajectoryLine('{"seq":3,"kind":"tool","tool":"bash","request":"shell","command":"dotnet test","path":null,"allowed":true,"reason":null}')).toBe('tool bash: dotnet test');
    expect(trajectoryLine('{"kind":"tool","tool":"edit","command":null,"path":"src/A.cs","allowed":true}')).toBe('tool edit: src/A.cs');
    expect(trajectoryLine('{"kind":"tool","tool":"web","command":null,"path":null,"allowed":false,"reason":"no network"}')).toBe('tool web (denied: no network)');
  });

  it('trajectoryLine_WhenTheLineIsAUsageEntry_ShouldShowTheTotal', () => {
    expect(trajectoryLine('{"kind":"usage","inputTokens":100,"outputTokens":50,"aiCredits":0.5,"total":12345}')).toBe('usage: 12,345 tokens so far');
  });

  it('trajectoryLine_WhenTheLineIsAnOrchestratorNote_ShouldShowTheStep', () => {
    expect(trajectoryLine('{"seq":1,"run":7,"source":"orchestrator","step":"Queued build 12"}')).toBe('Queued build 12');
  });

  it('trajectoryLine_WhenTheLineIsSomethingElse_ShouldShowItAsItIs', () => {
    expect(trajectoryLine('plain text')).toBe('plain text');
    expect(trajectoryLine('{"type":"tool","name":"bash"}')).toBe('{"type":"tool","name":"bash"}');
    expect(trajectoryLine('null')).toBe('null');
  });

  it('runProblems_WhenChecksFailed_ShouldCountEachKind', () => {
    expect(runProblems(row('Succeeded', { scenarioFailures: ['a'] }))).toBe('1 hidden scenario failed');
    expect(runProblems(row('Succeeded', { scenarioFailures: ['a', 'b'], guardFindings: ['c'] }))).toBe('2 hidden scenarios failed · 1 patch guard finding');
  });

  it('runProblems_WhenTheMutationScoreIsFlagged_ShouldSaySo', () => {
    expect(runProblems(row('Succeeded', { mutationFlag: "Mutation score 45% is below the run type's threshold of 60%" }))).toBe('mutation score below threshold');
  });

  it('mutationScore_WhenMutantsWereCounted_ShouldGiveKilledOfCountedRoundedDown', () => {
    expect(mutationScore(row('Succeeded', { mutantsKilled: 10, mutantsCounted: 12 }))).toBe('10 of 12 killed (83%)');
    expect(mutationScore(row('Succeeded', { mutantsKilled: 2, mutantsCounted: 3 }))).toBe('2 of 3 killed (66%)');
  });

  it('mutationScore_WhenNoMutantWasCounted_ShouldBeADash', () => {
    expect(mutationScore(row('Succeeded'))).toBe('–');
    expect(mutationScore(row('Succeeded', { mutantsKilled: 0, mutantsCounted: 0 }))).toBe('–');
  });

  it('runProblems_WhenEveryCheckPassed_ShouldBeEmpty', () => {
    expect(runProblems(row('Succeeded'))).toBe('');
  });

  it('outsidePlan_WhenThePatchChangedUnplannedFiles_ShouldCountThem', () => {
    expect(outsidePlan(row('Succeeded', { unplannedFiles: ['a.cs'] }))).toBe('1 file outside the plan');
    expect(outsidePlan(row('Succeeded', { unplannedFiles: ['a.cs', 'b.cs'] }))).toBe('2 files outside the plan');
  });

  it('outsidePlan_WhenThePatchStayedInsideThePlan_ShouldBeEmpty', () => {
    expect(outsidePlan(row('Succeeded'))).toBe('');
  });
});

describe('check against today\'s code (REQ-002 AC22)', () => {
  const outcome = (result: ScenarioCheckOutcome['result']) => ({ feature: 'f', scenario: 's', result, message: '' });

  it('stepsRepairedText_WhenRepaired_ShouldSayHowOften', () => {
    expect(stepsRepairedText(1)).toBe('The factory repaired its step definitions once until they built on today’s code.');
    expect(stepsRepairedText(2)).toBe('The factory repaired its step definitions 2 times until they built on today’s code.');
  });

  it('checkResultText_WhenAScenarioNeedsTheSeam_ShouldCallItFailingTodayUnlessARefactoring', () => {
    expect(checkResultText(outcome('needs-seam'), false)).toBe('fails today: needs the code seam');
    expect(checkResultText(outcome('needs-seam'), true)).toBe('needs the code seam: a refactoring adds no code');
  });

  it('checkResultText_WhenNotARefactoring_ShouldCallAPassingScenarioAGuard', () => {
    expect(checkResultText(outcome('passes'), false)).toBe('already passes today: guards existing behaviour');
    expect(checkResultText(outcome('fails'), false)).toBe('fails today');
  });

  it('checkResultText_WhenARefactoring_ShouldCallAFailingScenarioWrong', () => {
    expect(checkResultText(outcome('fails'), true)).toBe('fails today: does not describe today’s behaviour');
    expect(checkResultText(outcome('passes'), true)).toBe('passes today');
  });

  it('checkResultText_WhenAStepIsUnbound_ShouldSayItChecksNothing', () => {
    expect(checkResultText(outcome('unbound'), false)).toBe('checks nothing yet: a step has no binding');
  });

  it('checkResultText_WhenTheScenariosDidNotRun_ShouldNotBlameABinding', () => {
    expect(checkResultText(outcome('not-run'), false)).toBe('checks nothing yet: did not run on today’s code');
  });

  // REQ-002 AC25, ADR-0073: when the agent read the code.
  const research = (readAt: 'Idea' | 'Rules' | null, failed = false, listed = true) => ({
    existing: listed ? ['Targets can be set'] : [],
    changes: [],
    failed,
    readAt
  });

  it('researchNote_WhenReadBeforeTheFirstQuestion_ShouldSayItIsReadAgainForTheRules', () => {
    expect(researchNote(research('Idea'))).toBe('Read at the start; read again for the rules.');
  });

  it('researchNote_WhenReadAgainForTheRules_ShouldSaySo', () => {
    expect(researchNote(research('Rules'))).toBe('Read again for the rules.');
  });

  it('researchNote_WhenTheSecondReadFailed_ShouldSayTheListsAreOlder', () => {
    expect(researchNote(research('Idea', true))).toContain('these lists are from the start');
  });

  it('researchNote_WhenNothingCouldBeRead_ShouldWarnAboutQuestions', () => {
    expect(researchNote(research(null, true, false))).toContain('Could not read the code, so the agent may ask');
  });
});

describe('check in progress (REQ-002 AC35)', () => {
  const run = (over: Partial<ScenarioCheckRun>): ScenarioCheckRun => ({ step: 'Waiting', startedAt: '2026-12-13T10:00:00Z', startedBy: 'dev', automatic: false, commit: null, ...over });

  it('names each step, with the commit once it is known', () => {
    expect(checkStepText(run({}))).toBe('Waiting for another check to finish');
    expect(checkStepText(run({ step: 'Steps' }))).toBe('Step 1 of 2: Writing the step definitions');
    expect(checkStepText(run({ step: 'Scenarios' }))).toBe('Step 2 of 2: Running the hidden scenarios');
    expect(checkStepText(run({ step: 'Scenarios', commit: '0123456789abcdef' }))).toBe('Step 2 of 2: Running the hidden scenarios on 0123456789');
  });

  it('says whether the factory started it on its own', () => {
    expect(checkStartedBy(run({ automatic: true, startedBy: 'factory' }))).toBe('started by the factory');
    expect(checkStartedBy(run({ startedBy: 'anna' }))).toBe('started by anna');
  });
});

describe('readyCheckTarget', () => {
  it('readyCheckTarget_WhenTheCheckAgainstTodaysCodeIsMissingOrFails_ShouldPointAtTodaysCode', () => {
    expect(readyCheckTarget(SCENARIOS_CHECKED)).toBe('scenario-check');
    expect(readyCheckTarget('Every hidden scenario step has a binding')).toBe('scenario-check');
    expect(readyCheckTarget("A hidden scenario fails on today's code")).toBe('scenario-check');
  });

  it('readyCheckTarget_WhenAQuestionOrARuleIsMissing_ShouldPointAtItsSection', () => {
    expect(readyCheckTarget('Every open question is answered')).toBe('open-questions');
    expect(readyCheckTarget('Every rule is written in EARS')).toBe('rules');
  });

  it('readyCheckTarget_WhenTheDraftHasNoSectionForTheCheck_ShouldBeNull', () => {
    expect(readyCheckTarget('Why it matters is written')).toBeNull();
  });
});
