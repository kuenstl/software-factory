import { describe, expect, it } from 'vitest';
import { askedQuestions, nextUnanswered, questionState, roundAnswer, roundPicks, tabFor } from './round.ts';

describe('questionState', () => {
  it.each([
    ['yes', undefined, 'answered'],
    ['other', 'only on weekdays', 'answered'],
    ['other', '  ', 'none'],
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
    expect(roundAnswer(3, { 0: 'yes', 1: 'open', 2: 'other' }, { 2: ' only on weekdays ' })).toBe('1. yes\n3. only on weekdays');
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
  const turn = 'Before I propose the idea, 2 questions:\n\n1. Early end: Should it end early?\n   Recommended: Yes. It runs 30 minutes.\n2. Next day: Is it over?';

  it('askedQuestions_WhenTheTurnIsARound_ShouldReadTitlesAndRecommendations', () => {
    expect(askedQuestions(turn)).toEqual([
      { title: 'Early end', recommendation: 'Yes. It runs 30 minutes.' },
      { title: 'Next day', recommendation: '' }
    ]);
  });

  it('askedQuestions_WhenTheTurnIsNoRound_ShouldBeNull', () => {
    expect(askedQuestions('What does this ticket change?\n\nA boost for 30 minutes.')).toBeNull();
  });
});

describe('roundPicks', () => {
  const questions = [
    { title: 'Early end', recommendation: 'Yes. It runs 30 minutes.' },
    { title: 'Above 30 °C', recommendation: 'Yes.' },
    { title: 'Next day', recommendation: 'Yes.' }
  ];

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
