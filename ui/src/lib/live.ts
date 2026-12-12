// Live updates (REQ-030, ADR-0032): follows the backend's event stream and says which areas changed.
import { authorization } from './api.ts';

/** The areas the backend announces; a page's load depends on `factory:<area>` (`areaKey`). */
export const AREAS = ['tickets', 'refinements', 'plans', 'runs', 'reviews', 'audit', 'progress'] as const;
export type Area = (typeof AREAS)[number];

/** What a load function passes to SvelteKit's `depends`, and the layout to `invalidate`. */
export const areaKey = (area: Area): `factory:${Area}` => `factory:${area}`;

export const isArea = (value: string): value is Area => (AREAS as readonly string[]).includes(value);

/** One Server-Sent Event: its type (`message` when it names none) and its data. */
export interface StreamEvent {
  type: string;
  data: string;
}

/**
 * Splits what the stream sent so far into whole events and the rest, which waits for more text.
 * The subset of the SSE format the backend writes: `event:` and `data:` fields, a blank line ends
 * an event, `:` starts a comment, and lines end in LF, CRLF or CR.
 */
export function parseEvents(text: string): { events: StreamEvent[]; rest: string } {
  const events: StreamEvent[] = [];
  const blocks = text.split(/\r\n\r\n|\n\n|\r\r/);
  const rest = blocks.pop() ?? '';
  for (const block of blocks) {
    let type = 'message';
    const data: string[] = [];
    for (const line of block.split(/\r\n|\n|\r/)) {
      if (line === '' || line.startsWith(':')) {
        continue;
      }

      const colon = line.indexOf(':');
      const field = colon < 0 ? line : line.slice(0, colon);
      const value = colon < 0 ? '' : line.slice(colon + 1).replace(/^ /, '');
      if (field === 'event') {
        type = value;
      } else if (field === 'data') {
        data.push(value);
      }
    }

    events.push({ type, data: data.join('\n') });
  }

  return { events, rest };
}

/** How the stream is doing, for the frame to show. */
export type LiveState = 'connecting' | 'live' | 'reconnecting';

export interface FollowOptions {
  /**
   * The stream is open. What changed before it opened (while the page loaded, or while the stream
   * was broken) is unknown, so the frame reads everything again.
   */
  onReady(): void;
  onChange(area: Area): void;
  onState?(state: LiveState): void;
  fetcher?: typeof fetch;
  /** Waits before the next attempt; tests pass one that does not wait. */
  wait?(ms: number, signal: AbortSignal): Promise<void>;
  /** How long the stream may stay silent before it counts as dead; tests shorten it. */
  silence?: number;
}

/**
 * The backend sends a keep-alive every 15 s (`ChangeFeed.KeepAlive`); a stream silent for three
 * times that is dead even if the connection looks open, e.g. after the laptop slept (REQ-030 AC5).
 */
export const SILENCE = 45_000;

/** The delay before the n-th attempt to connect again (0-based): 1 s, doubling, at most 30 s. */
export function retryDelay(attempt: number): number {
  return Math.min(30_000, 1000 * 2 ** attempt);
}

/** Waits `ms`, or less when `signal` aborts; leaves no listener behind either way. */
export function sleep(ms: number, signal: AbortSignal): Promise<void> {
  return new Promise((resolve) => {
    const done = () => {
      clearTimeout(timer);
      signal.removeEventListener('abort', done);
      resolve();
    };
    const timer = setTimeout(done, ms);
    signal.addEventListener('abort', done, { once: true });
  });
}

/**
 * Follows `/api/events` until the returned function is called. It reads the stream with `fetch`,
 * not `EventSource`, so the desktop token goes in the `Authorization` header and never in the
 * address (REQ-030 AC5). When the stream ends, fails or stays silent too long it connects again
 * after `retryDelay`.
 */
export function follow(options: FollowOptions): () => void {
  const fetcher = options.fetcher ?? fetch;
  const wait = options.wait ?? sleep;
  const silence = options.silence ?? SILENCE;
  const stop = new AbortController();
  const signal = stop.signal;

  void (async () => {
    let attempt = 0;
    options.onState?.('connecting');
    while (!signal.aborted) {
      let ready = false;
      try {
        const response = await fetcher('/api/events', { headers: { Accept: 'text/event-stream', ...authorization() }, signal });
        if (response.ok && response.body) {
          for await (const event of readEvents(response.body, signal, silence)) {
            if (event.type === 'ready') {
              ready = true;
              attempt = 0;
              options.onState?.('live');
              options.onReady();
            } else if (event.type === 'changed' && isArea(event.data)) {
              options.onChange(event.data);
            }
          }
        }
      } catch {
        // A refusal, a network error or the end of the page: try again below unless stopped.
      }

      if (signal.aborted) {
        break;
      }

      options.onState?.('reconnecting');
      await wait(retryDelay(ready ? 0 : attempt), signal);
      attempt = ready ? 1 : attempt + 1;
    }
  })();

  return () => stop.abort();
}

/** The events of one connection; it ends when the stream ends, is stopped or says nothing for `silence` ms. */
async function* readEvents(body: ReadableStream<Uint8Array>, signal: AbortSignal, silence: number): AsyncGenerator<StreamEvent> {
  const reader = body.getReader();
  const decoder = new TextDecoder();
  const cancel = () => void reader.cancel().catch(() => {});
  signal.addEventListener('abort', cancel);
  try {
    let text = '';
    for (;;) {
      // Cancelling makes the pending read end, as if the backend had closed the stream.
      const timer = setTimeout(cancel, silence);
      const { done, value } = await reader.read().finally(() => clearTimeout(timer));
      if (done) {
        return;
      }

      const parsed = parseEvents(text + decoder.decode(value, { stream: true }));
      text = parsed.rest;
      yield* parsed.events;
    }
  } finally {
    signal.removeEventListener('abort', cancel);
  }
}
