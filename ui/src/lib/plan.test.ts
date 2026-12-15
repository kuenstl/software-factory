import { describe, expect, it } from 'vitest';
import { checkSummary, elapsedText, fileName, highestRisk, nameParts, parseCheck, stepText, taskNeedsLook, testSentence, withdrawText, writingStepDone } from './plan.ts';

describe('parseCheck', () => {
  it('parseCheck_WhenTheCheckNamesATestWithInputs_ShouldSplitClassNameSentenceAndInputs', () => {
    expect(parseCheck('ThermostatTests: EffectiveTarget_WhenAtNight_ShouldBeThreeDegreesLower (23:00 and 05:59)')).toEqual({
      kind: 'test',
      testClass: 'ThermostatTests',
      method: 'EffectiveTarget_WhenAtNight_ShouldBeThreeDegreesLower',
      sentence: 'Effective target when at night should be three degrees lower',
      inputs: ['23:00', '05:59']
    });
  });

  it('parseCheck_WhenTheInputsAreAListWithUnits_ShouldKeepEachValueWhole', () => {
    const check = parseCheck('ThermostatTests: SetTarget_WhenOutsideSafeRange_ShouldBeRejected (4 °C and 31 °C)');

    expect(check.kind === 'test' && check.inputs).toEqual(['4 °C', '31 °C']);
  });

  it('parseCheck_WhenTheTestHasNoInputs_ShouldHaveNone', () => {
    const check = parseCheck('ThermostatTests: SetTarget_WhenRejected_ShouldKeepTheCurrentTarget');

    expect(check.kind === 'test' && check.inputs).toEqual([]);
  });

  it.each([
    'HeatingScheduleTests pass on the current code (Monday 07:00, 09:00, Friday 15:00)',
    'Every HeatingScheduleTests test still passes, unchanged',
    'Note: run the suite',
    ''
  ])('parseCheck_WhenTheCheckIsNotATestName_ShouldStayText (%s)', (text) => {
    expect(parseCheck(text)).toEqual({ kind: 'text', text });
  });
});

describe('testSentence', () => {
  it.each([
    ['StatusScreen_WhenOpened_ShouldShowTheFirmwareVersion', 'Status screen when opened should show the firmware version'],
    ['Average_WhenNoHoursRecorded_ShouldBeZero', 'Average when no hours recorded should be zero'],
    ['ParseHTTPHeader_When2Values_ShouldKeepBoth', 'Parse HTTP header when 2 values should keep both']
  ])('testSentence_WhenGiven %s_ShouldReadAsASentence', (method, sentence) => {
    expect(testSentence(method)).toBe(sentence);
  });
});

describe('nameParts', () => {
  it('nameParts_WhenTheNameHasDotsAndUnderscores_ShouldEndEachPartAtOne', () => {
    expect(nameParts('ThermostatTests.EffectiveTarget_WhenAtNight')).toEqual(['ThermostatTests.', 'EffectiveTarget_', 'WhenAtNight']);
  });
});

describe('writing steps', () => {
  it('stepText_WhenGivenEachStep_ShouldSayWhatTheAgentDoes', () => {
    expect([stepText('Waiting'), stepText('Research'), stepText('Plan')]).toEqual([
      'Waiting for another plan to finish',
      'Researching the code',
      'Planning the tasks'
    ]);
  });

  it('writingStepDone_WhenAtPlan_ShouldCountResearchDoneOnly', () => {
    expect([writingStepDone('Plan', 'Research'), writingStepDone('Plan', 'Plan'), writingStepDone('Research', 'Research'), writingStepDone('Waiting', 'Research')]).toEqual([
      true,
      false,
      false,
      false
    ]);
  });

  it.each([
    [0, '0 s'],
    [45_900, '45 s'],
    [65_000, '1 min 05 s'],
    [750_000, '12 min 30 s'],
    [-5_000, '0 s']
  ])('elapsedText_WhenGiven %i ms_ShouldRead %s', (ms, text) => {
    expect(elapsedText(ms)).toBe(text);
  });
});

describe('risk', () => {
  it('highestRisk_WhenTasksHaveTiers_ShouldBeTheHighest', () => {
    expect(highestRisk([{ risk: 'Low' }, { risk: 'High' }, { risk: 'Medium' }])).toBe('High');
    expect(highestRisk([{ risk: 'Low' }, {}])).toBe('Low');
    expect(highestRisk([])).toBeNull();
  });

  it('fileName_WhenGivenAPath_ShouldBeItsLastPart', () => {
    expect(fileName('src/Acme.Thermostat/Thermostat.cs')).toBe('Thermostat.cs');
    expect(fileName('README')).toBe('README');
  });
});

describe('checkSummary', () => {
  it('checkSummary_WhenTheCheckNamesATest_ShouldBeItsSentence', () => {
    expect(checkSummary('ThermostatTests: EffectiveTarget_WhenAtNight_ShouldBeThreeDegreesLower (23:00)')).toBe('Effective target when at night should be three degrees lower');
  });

  it('checkSummary_WhenTheCheckIsMarkdown_ShouldBeItsFirstLineWithoutMarks', () => {
    expect(checkSummary('\n- Run `dotnet test` and see **both** fail\n- Then fix `EffectiveTarget`')).toBe('Run dotnet test and see both fail');
  });

  it('checkSummary_WhenTheCheckIsEmpty_ShouldBeEmpty', () => {
    expect(checkSummary('  ')).toBe('');
  });
});

describe('taskNeedsLook', () => {
  const task = { title: 'Reject a setpoint outside 5–30 °C', files: ['src/Acme.Thermostat/Thermostat.cs'], rules: [1], check: 'dotnet test', size: 'M' };

  it('taskNeedsLook_WhenTheTaskPassesItsChecks_ShouldBeFalse', () => {
    expect(taskNeedsLook(task, 2)).toBe(false);
  });

  it.each([
    ['no title', { ...task, title: ' ' }],
    ['no file', { ...task, files: [] }],
    ['no rule', { ...task, rules: [] }],
    ['an unknown rule', { ...task, rules: [3] }],
    ['no check', { ...task, check: '' }],
    ['size L', { ...task, size: 'L' }]
  ])('taskNeedsLook_WhenTheTaskFailsACheck_ShouldBeTrue (%s)', (_, t) => {
    expect(taskNeedsLook(t, 2)).toBe(true);
  });
});

describe('withdrawText (REQ-034 AC18)', () => {
  it('withdrawText_WhenNoRunAndNoSubIssues_ShouldSayThePlanBecomesADraft', () => {
    expect(withdrawText(null, 0, 'sub-task', 'Jira')).toBe(
      'To change the plan or answer a new open question, withdraw the approval: the plan becomes a draft again.'
    );
  });

  it('withdrawText_WhenTheRunWaitsAndSubIssuesWereWritten_ShouldSayTheRunIsCancelledAndTheyStay', () => {
    expect(withdrawText({ id: 7, status: 'Planned' }, 2, 'sub-issue', 'GitHub')).toBe(
      'To change the plan or answer a new open question, withdraw the approval: the plan becomes a draft again; run 7, which has not started, is cancelled; the 2 sub-issues in GitHub stay as they are.'
    );
  });

  it('withdrawText_WhenTheRunIsRunning_ShouldSayToWaitForItsEnd', () => {
    expect(withdrawText({ id: 7, status: 'Running' }, 1, 'sub-task', 'Jira')).toBe('Run 7 is running; the approval can be withdrawn once it has ended.');
  });
});
