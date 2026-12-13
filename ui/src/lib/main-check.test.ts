import { describe, expect, it } from 'vitest';
import { mainCheckText } from './main-check.ts';
import type { MainCheck } from './types.ts';

const check = (over: Partial<MainCheck>): MainCheck => ({
  state: 'UpToDate',
  mainCommit: 'abc',
  commitsBehind: 0,
  conflicts: [],
  reason: null,
  ...over
});

describe('mainCheckText (REQ-s7r2 AC3, AC4)', () => {
  it('says a pull request on main is up to date', () => {
    expect(mainCheckText(check({}))).toEqual({ text: 'Up to date with main.', attention: false, conflicts: [] });
  });

  it('counts the commits behind for a clean merge', () => {
    expect(mainCheckText(check({ state: 'BehindClean', commitsBehind: 1 })).text).toBe('1 commit behind main, merges cleanly.');
  });

  it('names the conflicting files and points to Run again', () => {
    const text = mainCheckText(check({ state: 'BehindConflicts', commitsBehind: 3, conflicts: ['src/A.cs', 'src/B.cs'] }));
    expect(text.attention).toBe(true);
    expect(text.conflicts).toEqual(['src/A.cs', 'src/B.cs']);
    expect(text.text).toBe('3 commits behind main, conflicts in 2 files. "Run again" on the run\'s page starts a new run on the current main.');
  });

  it('gives the reason when git could not answer', () => {
    expect(mainCheckText(check({ state: 'NotChecked', reason: 'The diff does not apply' })).text).toBe('Not checked against main: The diff does not apply.');
  });
});
