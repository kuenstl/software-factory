import { describe, expect, it } from 'vitest';
import { ApiError, attempt, get, REQUEST_HEADER, send } from './api';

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

  it('attempt_WhenTheAnswerIsNotJson_ShouldSayTheFactoryAnswered', async () => {
    const proxy = fakeFetch(new Response('<html>Sign in</html>', { status: 200 }));

    expect(await attempt(() => send('POST', '/runs', {}, proxy))).toBe('The factory answered, but not with JSON. Is a proxy in between?');
  });

  it('attempt_WhenTheWriteHasABug_ShouldThrowIt', async () => {
    const bug = new Error('refinement is null');

    await expect(attempt(async () => Promise.reject(bug))).rejects.toBe(bug);
  });
});
