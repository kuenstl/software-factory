import { describe, expect, it } from 'vitest';
import { adoptToken, ApiError, attempt, authorization, get, getFile, REQUEST_HEADER, send, TOKEN_KEY } from './api';

type Call = { url: string; init: RequestInit };

function fakeFetch(response: Response, calls: Call[] = []): typeof fetch {
  return (async (url: string, init: RequestInit) => {
    calls.push({ url, init });
    return response;
  }) as typeof fetch;
}

const json = (body: unknown, status = 200) => new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } });

describe('get', () => {
  it('get_WhenTheApiAnswers_ShouldReadTheJsonUnderApi', async () => {
    const calls: Call[] = [];

    const me = await get<{ user: string }>('/me', fakeFetch(json({ user: 'demo.developer' }), calls));

    expect(me.user).toBe('demo.developer');
    expect(calls[0].url).toBe('/api/me');
  });

  it('get_WhenTheApiRefuses_ShouldThrowTheProblemDetail', async () => {
    const problem = json({ title: 'Not Found', detail: 'Ticket ACME-999 is unknown.', status: 404 }, 404);

    const error = (await get('/refinements/ACME-999', fakeFetch(problem)).catch((e: unknown) => e)) as ApiError;

    expect(error).toBeInstanceOf(ApiError);
    expect(error.status).toBe(404);
    expect(error.message).toBe('Ticket ACME-999 is unknown.');
  });

  it('get_WhenNotSignedIn_ShouldSaySo', async () => {
    const error = (await get('/overview', fakeFetch(new Response(null, { status: 401 }))).catch((e: unknown) => e)) as ApiError;

    expect(error.message).toBe('You are not signed in.');
  });
});

describe('getFile', () => {
  it('getFile_WhenTheApiAnswers_ShouldGiveTheBytesUnderApi', async () => {
    const calls: Call[] = [];

    const file = await getFile('/runs/7/evidence', fakeFetch(new Response(new Uint8Array([80, 75, 3, 4]), { status: 200 }), calls));

    expect(new Uint8Array(await file.arrayBuffer())).toEqual(new Uint8Array([80, 75, 3, 4]));
    expect(calls[0].url).toBe('/api/runs/7/evidence');
  });

  it('getFile_WhenSent_ShouldCarryTheRequestHeaderTheAuditedDownloadNeeds', async () => {
    const calls: Call[] = [];

    await getFile('/runs/7/evidence', fakeFetch(new Response(new Uint8Array([80]), { status: 200 }), calls));
    await get('/runs/7/evidence/check', fakeFetch(json({ intact: true }), calls));

    expect(calls.map((c) => (c.init.headers as Record<string, string>)[REQUEST_HEADER])).toEqual(['1', '1']);
  });

  it('getFile_WhenTheApiRefuses_ShouldThrowTheProblemDetail', async () => {
    const problem = json({ title: 'Not Found', detail: 'Run 7 has no evidence bundle', status: 404 }, 404);

    const error = (await getFile('/runs/7/evidence', fakeFetch(problem)).catch((e: unknown) => e)) as ApiError;

    expect(error.status).toBe(404);
    expect(error.message).toBe('Run 7 has no evidence bundle');
  });
});

describe('send', () => {
  it('send_WhenWriting_ShouldCarryTheRequestHeader', async () => {
    const calls: Call[] = [];

    await send('POST', '/refinements/ACME-101/start', undefined, fakeFetch(json({}), calls));

    expect((calls[0].init.headers as Record<string, string>)[REQUEST_HEADER]).toBeTruthy();
    expect(calls[0].init.method).toBe('POST');
  });

  it('send_WhenThereIsABody_ShouldSendItAsJson', async () => {
    const calls: Call[] = [];

    await send('POST', '/refinements/1/reply', { answer: 'Yes' }, fakeFetch(json({}), calls));

    expect(calls[0].init.body).toBe('{"answer":"Yes"}');
    expect((calls[0].init.headers as Record<string, string>)['Content-Type']).toBe('application/json');
  });

  it('send_WhenTheApiAnswersNoContent_ShouldSucceedWithoutABody', async () => {
    const result = await send<void>('POST', '/review/findings/3/decision', { accept: true }, fakeFetch(new Response(null, { status: 204 })));

    expect(result).toBeUndefined();
  });

  it('send_WhenTheStateForbidsIt_ShouldThrowTheReason', async () => {
    const conflict = json({ title: 'Conflict', detail: 'Only a draft can be approved.', status: 409 }, 409);

    const error = (await send('POST', '/refinements/1/approve', undefined, fakeFetch(conflict)).catch((e: unknown) => e)) as ApiError;

    expect(error.status).toBe(409);
    expect(error.message).toBe('Only a draft can be approved.');
  });
});

describe('attempt', () => {
  it('attempt_WhenTheWriteIsDone_ShouldBeNull', async () => {
    expect(await attempt(() => send('POST', '/review/pull-requests/1/review', undefined, fakeFetch(new Response(null, { status: 204 }))))).toBeNull();
  });

  it('attempt_WhenTheApiRefuses_ShouldBeTheReason', async () => {
    const conflict = json({ title: 'Conflict', detail: 'The draft is not ready.', status: 409 }, 409);

    expect(await attempt(() => send('POST', '/refinements/1/approve', undefined, fakeFetch(conflict)))).toBe('The draft is not ready.');
  });

  it('attempt_WhenTheBackendCannotBeReached_ShouldSaySo', async () => {
    const offline = (async () => {
      throw new TypeError('Failed to fetch');
    }) as unknown as typeof fetch;

    expect(await attempt(() => send('POST', '/runs', {}, offline))).toBe('The factory cannot be reached. Is the backend running?');
  });
});

function memoryTokens(): Map<string, string> & { getItem(k: string): string | null; setItem(k: string, v: string): void } {
  const map = new Map<string, string>();
  return Object.assign(map, {
    getItem: (k: string) => map.get(k) ?? null,
    setItem: (k: string, v: string) => void map.set(k, v)
  });
}

describe('desktop token', () => {
  it('adoptToken_WhenTheAddressCarriesAToken_ShouldKeepItAndDropItFromTheAddress', () => {
    const tokens = memoryTokens();

    const clean = adoptToken(new URL('http://127.0.0.1:5123/runs#token=abc123'), tokens);

    expect(tokens.getItem(TOKEN_KEY)).toBe('abc123');
    expect(clean?.toString()).toBe('http://127.0.0.1:5123/runs');
  });

  it('adoptToken_WhenTheFragmentHasMore_ShouldKeepTheRest', () => {
    const clean = adoptToken(new URL('http://127.0.0.1:5123/#token=abc&hunk=3'), memoryTokens());

    expect(clean?.hash).toBe('#hunk=3');
  });

  it('adoptToken_WhenThereIsNoToken_ShouldChangeNothing', () => {
    const tokens = memoryTokens();

    expect(adoptToken(new URL('http://localhost:5114/review#hunk=2'), tokens)).toBeNull();
    expect(tokens.size).toBe(0);
  });

  it('authorization_WhenATokenIsKept_ShouldBeABearerHeader', () => {
    const tokens = memoryTokens();
    tokens.setItem(TOKEN_KEY, 'abc123');

    expect(authorization(tokens)).toEqual({ Authorization: 'Bearer abc123' });
    expect(authorization(memoryTokens())).toEqual({});
    expect(authorization(undefined)).toEqual({});
  });
});
