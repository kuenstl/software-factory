import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { ACTIVITY_HEADER, activityHeader, elapsed, followActivity, newActivityKey, type AgentActivity } from './activity.ts';

describe('activity (REQ-002 AC29)', () => {
  beforeEach(() => vi.useFakeTimers());
  afterEach(() => vi.useRealTimers());

  it('newActivityKey_WhenMade_ShouldBe32HexDigits', () => {
    expect(newActivityKey((b) => b.fill(171))).toBe('ab'.repeat(16));
    expect(newActivityKey()).toMatch(/^[0-9a-f]{32}$/);
  });

  it('activityHeader_WhenGivenAKey_ShouldNameItInTheHeader', () => {
    expect(activityHeader('k1')).toEqual({ [ACTIVITY_HEADER]: 'k1' });
  });

  it('elapsed_WhenUnderAMinute_ShouldSaySeconds', () => {
    expect(elapsed(8.7)).toBe('8 s');
    expect(elapsed(65)).toBe('1 min 5 s');
  });

  it('followActivity_WhileWaiting_ShouldAskEachIntervalUntilStopped', async () => {
    const seen: (AgentActivity | null)[] = [];
    const reading: AgentActivity = { step: 'Reading the code', detail: 'Reading src/A.cs', actions: 1, startedAt: '' };
    const answers = [undefined, reading];
    const paths: string[] = [];
    const stop = followActivity('k1', (a) => seen.push(a), async (path) => (paths.push(path), answers.shift()), 1000);

    await vi.advanceTimersByTimeAsync(2000);
    stop();
    await vi.advanceTimersByTimeAsync(3000);

    expect(paths).toEqual(['/refinements/activity/k1', '/refinements/activity/k1']);
    expect(seen).toEqual([null, reading]);
  });

  it('followActivity_WhenAReadFails_ShouldKeepAsking', async () => {
    const seen: (AgentActivity | null)[] = [];
    let calls = 0;
    const stop = followActivity('k1', (a) => seen.push(a), async () => {
      calls++;
      if (calls === 1) throw new Error('offline');
      return undefined;
    }, 1000);

    await vi.advanceTimersByTimeAsync(2000);
    stop();

    expect(seen).toEqual([null]);
  });
});
