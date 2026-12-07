// What the review board keeps in the browser (REQ-026 AC2, AC6, ADR-0024): the layout choice and the
// hunks marked reviewed. Marks belong to one review of a pull request, so a new review starts unmarked.

export type Layout = 'unified' | 'split';

/** The part of `localStorage` the board uses; tests pass a stand-in. */
export type KeyValueStore = Pick<Storage, 'getItem' | 'setItem'>;

const LAYOUT_KEY = 'factory.review.layout';
const marksKey = (pullRequest: number) => `factory.review.reviewed.${pullRequest}`;

export function loadLayout(store: KeyValueStore): Layout {
  return store.getItem(LAYOUT_KEY) === 'split' ? 'split' : 'unified';
}

export function saveLayout(store: KeyValueStore, layout: Layout): void {
  store.setItem(LAYOUT_KEY, layout);
}

/** The hunk indexes marked reviewed in this review of the pull request; none when the marks belong to another review. */
export function loadMarks(store: KeyValueStore, pullRequest: number, reviewedAt: string): Set<number> {
  try {
    const saved = JSON.parse(store.getItem(marksKey(pullRequest)) ?? 'null') as { reviewedAt?: unknown; hunks?: unknown } | null;
    if (saved?.reviewedAt !== reviewedAt || !Array.isArray(saved.hunks)) {
      return new Set();
    }

    return new Set(saved.hunks.filter((h): h is number => Number.isInteger(h)));
  } catch {
    return new Set(); // unreadable marks count as none
  }
}

export function saveMarks(store: KeyValueStore, pullRequest: number, reviewedAt: string, hunks: Set<number>): void {
  store.setItem(marksKey(pullRequest), JSON.stringify({ reviewedAt, hunks: [...hunks].sort((a, b) => a - b) }));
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
