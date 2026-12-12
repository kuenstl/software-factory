// What the agent is doing while the chat waits for its turn (REQ-002 AC28, ADR-0080): a write names
// a key in a header, and the page reads the activity under that key until the write comes back.
import { get } from './api.ts';

/** The header a write names its activity key in. */
export const ACTIVITY_HEADER = 'X-Factory-Activity';

/** What the backend says the agent is doing for one request. */
export interface AgentActivity {
  step: string;
  detail: string | null;
  actions: number;
  startedAt: string;
}

/** How often the page asks while it waits. */
export const ACTIVITY_INTERVAL_MS = 1000;

/**
 * A fresh key: 32 hex digits. Made with `getRandomValues`, which also works on a plain-http server
 * address, where `crypto.randomUUID` does not exist.
 */
export function newActivityKey(fill: (bytes: Uint8Array<ArrayBuffer>) => void = (b) => crypto.getRandomValues(b)): string {
  const bytes = new Uint8Array(16);
  fill(bytes);
  return Array.from(bytes, (b) => b.toString(16).padStart(2, '0')).join('');
}

/** The extra header of a write that reports under `key`. */
export const activityHeader = (key: string): Record<string, string> => ({ [ACTIVITY_HEADER]: key });

/** How long the wait has lasted, in words: "8 s", "1 min 5 s". */
export function elapsed(seconds: number): string {
  const s = Math.max(0, Math.floor(seconds));
  return s < 60 ? `${s} s` : `${Math.floor(s / 60)} min ${s % 60} s`;
}

/**
 * Asks for the activity under `key` every `interval` ms and hands each answer to `seen` (`null` while
 * nothing runs under the key yet). A failed read is passed over; the next one tries again.
 * Returns the function that stops it.
 */
export function followActivity(
  key: string,
  seen: (activity: AgentActivity | null) => void,
  read: (path: string) => Promise<AgentActivity | undefined> = (path) => get<AgentActivity | undefined>(path),
  interval = ACTIVITY_INTERVAL_MS
): () => void {
  let stopped = false;
  const ask = async () => {
    try {
      const activity = await read(`/refinements/activity/${encodeURIComponent(key)}`);
      if (!stopped) {
        seen(activity ?? null);
      }
    } catch {
      // The write itself reports a broken connection; this line just stays as it was.
    }
  };
  const timer = setInterval(ask, interval);
  return () => {
    stopped = true;
    clearInterval(timer);
  };
}
