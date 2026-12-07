import { describe, expect, it } from 'vitest';
import { loadShell } from './shell';

const json = (body: unknown) => new Response(JSON.stringify(body), { status: 200 });

describe('loadShell', () => {
  it('loadShell_WhenSignedIn_ShouldReadMeAndTheOverview', async () => {
    const fetcher = (async (url: string) =>
      url === '/api/me' ? json({ user: 'demo.developer', mode: 'Demo' }) : json({ items: [], stages: [], tickets: [] })) as typeof fetch;

    const shell = await loadShell(fetcher);

    expect(shell.me?.user).toBe('demo.developer');
    expect(shell.problem).toBeNull();
  });

  it('loadShell_WhenNotSignedIn_ShouldReturnTheReasonInsteadOfThrowing', async () => {
    const fetcher = (async () => new Response(null, { status: 401 })) as typeof fetch;

    const shell = await loadShell(fetcher);

    expect(shell.problem).toEqual({ status: 401, message: 'You are not signed in.' });
    expect(shell.overview).toBeNull();
  });

  it('loadShell_WhenTheBackendIsDown_ShouldSaySo', async () => {
    const fetcher = (async () => {
      throw new TypeError('Failed to fetch');
    }) as typeof fetch;

    const shell = await loadShell(fetcher);

    expect(shell.problem?.message).toBe('The factory cannot be reached. Is the backend running?');
  });
});
