import { describe, expect, it } from 'vitest';
import { limit, minutes, shortCommit, showsTokens, tokenNeedsReplacing, tokenStateClass, tokenStateText, tokensNeedAction } from './health';
import type { RunBudget, Token } from './types';

const token = (state: Token['state'], daysLeft: number | null = null, stored = true): Token => ({
  secret: 'jira-token',
  for: 'Jira',
  stored,
  required: true,
  expiresOn: daysLeft === null ? null : '2027-03-01',
  daysLeft,
  state
});

describe('tokenStateText', () => {
  it('counts the days left before a token expires (REQ-008 AC2)', () => {
    expect(tokenStateText(token('ExpiresSoon', 14))).toBe('Expires in 14 days');
    expect(tokenStateText(token('ExpiresSoon', 1))).toBe('Expires tomorrow');
    expect(tokenStateText(token('ExpiresSoon', 0))).toBe('Expires today');
  });

  it('names every other state in words', () => {
    expect(tokenStateText(token('Expired', -3))).toBe('Expired');
    expect(tokenStateText(token('Valid', 90))).toBe('Valid');
    expect(tokenStateText(token('Missing', null, false))).toBe('Not stored');
    expect(tokenStateText(token('Unknown'))).toBe('Expiry not recorded');
    expect(tokenStateText(token('Unknown', null, false))).toBe('Not stored (optional)');
  });
});

describe('tokenStateClass', () => {
  it('marks a token someone must act on as bad, a valid one as filled', () => {
    expect(tokenStateClass(token('ExpiresSoon', 3))).toBe('bad');
    expect(tokenStateClass(token('Expired', -1))).toBe('bad');
    expect(tokenStateClass(token('Missing', null, false))).toBe('bad');
    expect(tokenStateClass(token('Valid', 30))).toBe('filled');
    expect(tokenStateClass(token('Unknown'))).toBe('');
  });
});

describe('tokensNeedAction', () => {
  it('is false only when every token is valid', () => {
    expect(tokensNeedAction([token('Valid', 30)])).toBe(false);
    expect(tokensNeedAction([token('Valid', 30), token('Unknown')])).toBe(true);
    expect(tokensNeedAction([])).toBe(false);
  });
});

describe('budgets', () => {
  it('writes limits and timeouts as people read them', () => {
    expect(limit(400000)).toBe('400,000');
    expect(limit(null)).toBe('No limit');
    expect(minutes(40)).toBe('40 min');
    expect(minutes(120)).toBe('2 h');
    expect(minutes(90)).toBe('1 h 30 min');
  });
});

describe('tokenNeedsReplacing', () => {
  it('asks for a new token when it is missing, expired or expires soon (REQ-008 AC5)', () => {
    expect(tokenNeedsReplacing(token('Missing', null, false))).toBe(true);
    expect(tokenNeedsReplacing(token('Expired', -1))).toBe(true);
    expect(tokenNeedsReplacing(token('ExpiresSoon', 3))).toBe(true);
    expect(tokenNeedsReplacing(token('Valid', 90))).toBe(false);
    expect(tokenNeedsReplacing(token('Unknown'))).toBe(false);
  });
});

describe('showsTokens', () => {
  const budget = (maxTokens: number | null): RunBudget => ({ runType: 'default', maxAiCredits: 200, maxTokens, timeoutMinutes: 40 });

  it('shows the token column only when a budget sets tokens (ADR-2ksp)', () => {
    expect(showsTokens([budget(null), budget(400_000)])).toBe(true);
    expect(showsTokens([budget(null)])).toBe(false);
    expect(showsTokens([])).toBe(false);
  });
});

describe('shortCommit', () => {
  it('cuts a git commit id to seven characters and leaves anything else', () => {
    expect(shortCommit('0123456789abcdef0123456789abcdef01234567')).toBe('0123456');
    expect(shortCommit('0123456789abcdef0123456789abcdef01234567-dirty')).toBe('0123456-dirty');
    expect(shortCommit('working copy')).toBe('working copy');
    expect(shortCommit(null)).toBeNull();
  });
});

describe('limit', () => {
  it('shows AI Credits with their decimals', () => {
    expect(limit(12.5)).toBe('12.5');
    expect(limit(null)).toBe('No limit');
  });
});
