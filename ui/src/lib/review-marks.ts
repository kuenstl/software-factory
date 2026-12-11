// What the review board keeps in the browser (REQ-026 AC2, AC6, ADR-0026, ADR-0047): the layout choice
// and the files marked viewed. Marks belong to one review of a pull request, so a new review starts unmarked.

export type Layout = 'unified' | 'split';

/** The part of `localStorage` the board uses; tests pass a stand-in. */
export type KeyValueStore = Pick<Storage, 'getItem' | 'setItem'>;

const LAYOUT_KEY = 'factory.review.layout';
/** Per-hunk marks of ADR-0026 lived under `factory.review.reviewed.<id>`; they are ignored. */
const marksKey = (pullRequest: number) => `factory.review.viewed.${pullRequest}`;

export function loadLayout(store: KeyValueStore): Layout {
  return store.getItem(LAYOUT_KEY) === 'split' ? 'split' : 'unified';
}

export function saveLayout(store: KeyValueStore, layout: Layout): void {
  store.setItem(LAYOUT_KEY, layout);
}

/** The file paths marked viewed in this review of the pull request; none when the marks belong to another review. */
export function loadMarks(store: KeyValueStore, pullRequest: number, reviewedAt: string): Set<string> {
  try {
    const saved = JSON.parse(store.getItem(marksKey(pullRequest)) ?? 'null') as { reviewedAt?: unknown; files?: unknown } | null;
    if (saved?.reviewedAt !== reviewedAt || !Array.isArray(saved.files)) {
      return new Set();
    }

    return new Set(saved.files.filter((f): f is string => typeof f === 'string'));
  } catch {
    return new Set(); // unreadable marks count as none
  }
}

export function saveMarks(store: KeyValueStore, pullRequest: number, reviewedAt: string, files: Set<string>): void {
  store.setItem(marksKey(pullRequest), JSON.stringify({ reviewedAt, files: [...files].sort() }));
}

/** The browser's storage, or one that forgets when it cannot be used (private windows, tests). */
export function browserStore(): KeyValueStore {
  try {
    const probe = '__factory_probe__';
    localStorage.setItem(probe, probe);
    localStorage.removeItem(probe);
    return localStorage;
  } catch {
    const memory = new Map<string, string>();
    return { getItem: (k) => memory.get(k) ?? null, setItem: (k, v) => void memory.set(k, v) };
  }
}
