import { afterEach, describe, expect, it, vi } from 'vitest';
import { TOKEN_KEY } from './api';
import { areaKey, follow, isArea, parseEvents, retryDelay, sleep, type Area, type LiveState } from './live';

describe('parseEvents', () => {
  it('parseEvents_WhenWholeEventsArrive_ShouldReadTheirTypeAndData', () => {
    const { events, rest } = parseEvents('event: ready\ndata: \n\nevent: changed\ndata: runs\n\n');

    expect(events).toEqual([
      { type: 'ready', data: '' },
      { type: 'changed', data: 'runs' }
    ]);
    expect(rest).toBe('');
  });

  it('parseEvents_WhenAnEventIsCutOff_ShouldKeepItForTheNextChunk', () => {
    const first = parseEvents('event: changed\ndata: ru');
    const second = parseEvents(first.rest + 'ns\n\n');

    expect(first.events).toEqual([]);
    expect(second.events).toEqual([{ type: 'changed', data: 'runs' }]);
  });

  it('parseEvents_WhenLinesEndInCrLf_ShouldReadThemToo', () => {
    expect(parseEvents('event: changed\r\ndata: audit\r\n\r\n').events).toEqual([{ type: 'changed', data: 'audit' }]);
  });

  it('parseEvents_WhenThereAreCommentsAndNoType_ShouldSkipTheCommentsAndCallItMessage', () => {
    expect(parseEvents(': keep-alive\ndata: a\ndata: b\n\n').events).toEqual([{ type: 'message', data: 'a\nb' }]);
  });
});

describe('retryDelay', () => {
  it('retryDelay_WhenAttemptsFail_ShouldDoubleUpToThirtySeconds', () => {
    expect([0, 1, 2, 3, 4, 5, 6].map(retryDelay)).toEqual([1000, 2000, 4000, 8000, 16000, 30000, 30000]);
  });
});

describe('areaKey', () => {
  it('areaKey_WhenGivenAnArea_ShouldNameTheDependencyOfTheLoads', () => {
    expect(areaKey('runs')).toBe('factory:runs');
  });

  it('isArea_WhenARunsProgressChanged_ShouldKnowTheArea', () => {
    // A running run's page reads again on "progress" (REQ-006 AC11).
    expect(isArea('progress')).toBe(true);
    expect(isArea('nothing')).toBe(false);
  });
});

/** A stream the test writes to; `end` closes it as when the backend stops. */
function stream() {
  let controller!: ReadableStreamDefaultController<Uint8Array>;
  const body = new ReadableStream<Uint8Array>({ start: (c) => void (controller = c) });
  const encoder = new TextEncoder();
  return {
    body,
    send: (text: string) => controller.enqueue(encoder.encode(text)),
    end: () => controller.close()
  };
}

type Stream = ReturnType<typeof stream>;

/**
 * Answers each connection with the next stream or status; once they are used up, a connection
 * waits until it is aborted, so the follower does not spin. Records the requests.
 */
function fakeServer(streams: (Stream | number)[]) {
  const requests: RequestInit[] = [];
  const fetcher = (async (_url: string, init: RequestInit) => {
    requests.push(init);
    const next = streams.shift();
    if (next === undefined) {
      return new Promise<Response>((_, reject) => init.signal?.addEventListener('abort', () => reject(new Error('aborted'))));
    }

    if (typeof next === 'number') {
      return new Response('', { status: next });
    }

    return new Response(next.body, { status: 200, headers: { 'Content-Type': 'text/event-stream' } });
  }) as typeof fetch;
  return { fetcher, requests };
}

/** Lets the follower's promises run. */
const settle = () => new Promise((resolve) => setTimeout(resolve, 0));

function recorder() {
  const log: string[] = [];
  const delays: number[] = [];
  const states: LiveState[] = [];
  return {
    log,
    delays,
    states,
    onReady: () => log.push('ready'),
    onChange: (area: Area) => log.push(area),
    onState: (state: LiveState) => states.push(state),
    wait: async (ms: number) => void delays.push(ms)
  };
}

afterEach(() => vi.unstubAllGlobals());

describe('follow', () => {
  it('follow_WhenTheStreamAnnouncesAreas_ShouldReportEachKnownArea', async () => {
    const s = stream();
    const server = fakeServer([s]);
    const r = recorder();
    const stop = follow({ ...r, fetcher: server.fetcher });

    s.send('event: ready\ndata: \n\nevent: changed\ndata: runs\n\nevent: changed\ndata: unknown\n\nevent: changed\ndata: audit\n\n');
    await settle();
    stop();

    expect(r.log).toEqual(['ready', 'runs', 'audit']);
    expect(r.states).toEqual(['connecting', 'live']);
    expect(server.requests[0].headers).toMatchObject({ Accept: 'text/event-stream' });
  });

  it('follow_WhenTheStreamBreaks_ShouldConnectAgainAndReportReadyAgain', async () => {
    const first = stream();
    const second = stream();
    const server = fakeServer([first, second]);
    const r = recorder();
    const stop = follow({ ...r, fetcher: server.fetcher });
    first.send('event: ready\ndata: \n\n');
    await settle();

    first.end();
    await settle();
    second.send('event: ready\ndata: \n\n');
    await settle();
    stop();

    expect(r.log).toEqual(['ready', 'ready']);
    expect(r.delays).toEqual([1000]);
    expect(r.states).toEqual(['connecting', 'live', 'reconnecting', 'live']);
  });

  it('follow_WhenTheBackendKeepsRefusing_ShouldWaitLongerEachTime', async () => {
    const s = stream();
    const server = fakeServer([503, 401, 503, s]);
    const r = recorder();
    const stop = follow({ ...r, fetcher: server.fetcher });

    await settle();
    s.send('event: ready\ndata: \n\n');
    await settle();
    stop();

    expect(r.delays).toEqual([1000, 2000, 4000]);
    expect(r.log).toEqual(['ready']);
  });

  it('follow_WhenTheDesktopBackendHandedOutAToken_ShouldSendItInTheHeader', async () => {
    vi.stubGlobal('sessionStorage', { getItem: (key: string) => (key === TOKEN_KEY ? 'secret' : null), setItem: () => {} });
    const server = fakeServer([stream()]);
    const stop = follow({ ...recorder(), fetcher: server.fetcher });

    await settle();
    stop();

    expect(server.requests[0].headers).toMatchObject({ Authorization: 'Bearer secret' });
  });

  it('follow_WhenTheStreamGoesSilent_ShouldConnectAgain', async () => {
    const first = stream();
    const second = stream();
    const server = fakeServer([first, second]);
    const r = recorder();
    const stop = follow({ ...r, fetcher: server.fetcher, silence: 30 });
    first.send('event: ready\ndata: \n\n');
    second.send('event: ready\ndata: \n\n');

    // The first stream stays open but says nothing, as after the laptop slept.
    await new Promise((resolve) => setTimeout(resolve, 50));
    stop();

    // On a slow machine the second stream may go silent too before the test stops.
    expect(server.requests.length).toBeGreaterThanOrEqual(2);
    expect(r.states.slice(0, 4)).toEqual(['connecting', 'live', 'reconnecting', 'live']);
  });

  it('follow_WhenKeepAlivesArrive_ShouldStayConnected', async () => {
    const s = stream();
    const server = fakeServer([s, stream()]);
    const r = recorder();
    const stop = follow({ ...r, fetcher: server.fetcher, silence: 300 });
    s.send('event: ready\ndata: \n\n');

    // Together longer than the silence, each gap well inside it.
    for (let i = 0; i < 4; i++) {
      await new Promise((resolve) => setTimeout(resolve, 100));
      s.send('event: ping\ndata: \n\n');
    }
    await settle();
    stop();

    expect(server.requests).toHaveLength(1);
    expect(r.log).toEqual(['ready']);
  });

  it('follow_WhenStopped_ShouldNotConnectAgain', async () => {
    const s = stream();
    const server = fakeServer([s, stream()]);
    const r = recorder();
    const stop = follow({ ...r, fetcher: server.fetcher });
    s.send('event: ready\ndata: \n\n');
    await settle();

    stop();
    await settle();

    expect(server.requests).toHaveLength(1);
    expect(server.requests[0].signal?.aborted).toBe(true);
    expect(r.delays).toEqual([]);
  });
});

describe('sleep', () => {
  /** A signal that counts its listeners. */
  function countingSignal() {
    const listeners = new Set<EventListenerOrEventListenerObject>();
    const signal = {
      aborted: false,
      addEventListener: (_: string, listener: EventListenerOrEventListenerObject) => void listeners.add(listener),
      removeEventListener: (_: string, listener: EventListenerOrEventListenerObject) => void listeners.delete(listener)
    } as unknown as AbortSignal;
    return { signal, listeners };
  }

  it('sleep_WhenTheTimeIsUp_ShouldLeaveNoListenerOnTheSignal', async () => {
    const { signal, listeners } = countingSignal();

    await sleep(1, signal);

    expect(listeners.size).toBe(0);
  });

  it('sleep_WhenAborted_ShouldEndAtOnce', async () => {
    const stop = new AbortController();
    const slept = sleep(60_000, stop.signal);

    stop.abort();

    await expect(slept).resolves.toBeUndefined();
  });
});
