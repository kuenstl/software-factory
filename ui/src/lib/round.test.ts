import { describe, expect, it } from 'vitest';
import { alternativeOf, askedQuestions, nextUnanswered, offeredChoices, questionState, roundAnswer, roundPicks, sameAnswer, tabFor } from './round.ts';

describe('questionState', () => {
  it.each([
    ['yes', undefined, 'answered'],
    ['other', 'only on weekdays', 'answered'],
    ['other', '  ', 'none'],
    ['alt-1', undefined, 'answered'],
    ['open', undefined, 'open'],
    [undefined, undefined, 'none']
  ] as const)('reads %s with %s as %s', (choice, other, expected) => {
    expect(questionState(choice, other)).toBe(expected);
  });
});

describe('nextUnanswered', () => {
  it('goes to the next question without a choice, wrapping around', () => {
    expect(nextUnanswered({ 0: 'yes', 2: 'open' }, 4, 0)).toBe(1);
    expect(nextUnanswered({ 0: 'yes', 1: 'yes', 2: 'open' }, 4, 2)).toBe(3);
    expect(nextUnanswered({ 1: 'yes', 2: 'yes', 3: 'open' }, 4, 3)).toBe(0);
  });

  it('stays when every other question has a choice', () => {
    expect(nextUnanswered({ 0: 'yes', 1: 'open' }, 2, 1)).toBe(1);
  });
});

describe('roundAnswer', () => {
  it('numbers the answers and leaves open questions out', () => {
    const three = [{ alternatives: [] }, { alternatives: [] }, { alternatives: [] }];
    expect(roundAnswer(three, { 0: 'yes', 1: 'open', 2: 'other' }, { 2: ' only on weekdays ' })).toBe('1. yes\n3. only on weekdays');
  });

  it('roundAnswer_WhenAnAlternativeIsPicked_ShouldSendItsAnswer', () => {
    const questions = [{ alternatives: [] }, { alternatives: [{ answer: 'Clamp it' }, { answer: 'Only on weekdays' }] }];
    expect(roundAnswer(questions, { 0: 'yes', 1: 'alt-1' }, {})).toBe('1. yes\n2. Only on weekdays');
  });
});

describe('alternatives (ADR-0087)', () => {
  it('offeredChoices_WhenAQuestionHasAlternatives_ShouldPutThemAfterTheRecommendation', () => {
    expect(offeredChoices(true, 2)).toEqual(['yes', 'alt-0', 'alt-1', 'other', 'open']);
    expect(offeredChoices(false, 0)).toEqual(['other', 'open']);
  });

  it('alternativeOf_WhenTheChoiceIsAnAlternative_ShouldGiveItsPosition', () => {
    expect([alternativeOf('alt-1'), alternativeOf('yes'), alternativeOf(undefined)]).toEqual([1, null, null]);
  });

  it('sameAnswer_WhenOnlyCaseOrAFullStopDiffers_ShouldMatch', () => {
    expect([sameAnswer('Only on weekdays', ' only on weekdays. '), sameAnswer('Clamp it', 'Clamp it to 30')]).toEqual([true, false]);
  });
});

describe('tabFor', () => {
  it.each([
    ['ArrowRight', 3, 0],
    ['ArrowLeft', 0, 3],
    ['Home', 2, 0],
    ['End', 1, 3],
    ['Enter', 1, null]
  ] as const)('moves %s from %i to %s of four', (key, current, expected) => {
    expect(tabFor(key, current, 4)).toBe(expected);
  });
});

describe('askedQuestions', () => {
  const turn =
    'Before I propose the idea, 2 questions:\n\n1. Early end: Should it end early?\n   Recommended: Yes. It runs 30 minutes.\n   Or: No — It always runs 30 minutes.\n2. Next day: Is it over?';

  it('askedQuestions_WhenTheTurnIsARound_ShouldReadTitlesRecommendationsAndAlternatives', () => {
    expect(askedQuestions(turn)).toEqual([
      { title: 'Early end', recommendation: 'Yes. It runs 30 minutes.', alternatives: ['No'] },
      { title: 'Next day', recommendation: '', alternatives: [] }
    ]);
  });

  it('askedQuestions_WhenTheTurnIsNoRound_ShouldBeNull', () => {
    expect(askedQuestions('What does this ticket change?\n\nA boost for 30 minutes.')).toBeNull();
  });
});

describe('roundPicks', () => {
  const questions = [
    { title: 'Early end', recommendation: 'Yes. It runs 30 minutes.', alternatives: [] },
    { title: 'Above 30 °C', recommendation: 'Yes.', alternatives: [] },
    { title: 'Next day', recommendation: 'Yes.', alternatives: ['Only on weekdays'] }
  ];

  it('roundPicks_WhenAnAlternativeWasPicked_ShouldMarkItAsAnAlternative', () => {
    expect(roundPicks('3. only on weekdays', questions)?.[2]).toEqual({ title: 'Next day', picked: 'alternative', text: 'Only on weekdays' });
  });

  it('roundPicks_WhenTheAnswerIsNumbered_ShouldNameEachQuestionAndItsPick', () => {
    expect(roundPicks('1. yes\n2. Lower it to 30 °C', questions)).toEqual([
      { title: 'Early end', picked: 'recommendation', text: 'Yes. It runs 30 minutes.' },
      { title: 'Above 30 °C', picked: 'own', text: 'Lower it to 30 °C' },
      { title: 'Next day', picked: 'open', text: '' }
    ]);
  });

  it('roundPicks_WhenTheAnswerIsNotNumbered_ShouldBeNull', () => {
    expect(roundPicks('Looks right.', questions)).toBeNull();
  });
});
