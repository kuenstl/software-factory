// Which pull request the review addresses name (REQ-026 AC14, ADR-jy5y): pure, so it is tested apart from the pages.

import type { BoardEntry } from './types';

/** The address of a pull request's own review page, below the review list. */
export function pullRequestHref(reviewPage: string, pullRequest: number): string {
  return `${reviewPage}/${pullRequest}`;
}

/**
 * The pull request an older review address names: `?pr=<id>` first, then `#pr-<id>`; `null` without one.
 * The review list sends such an address on to the pull request's own page.
 */
export function legacyChoice(url: Pick<URL, 'hash'> & { searchParams: Pick<URLSearchParams, 'get'> }): number | null {
  const fromQuery = url.searchParams.get('pr');
  if (fromQuery !== null && /^\d+$/.test(fromQuery)) return Number(fromQuery);

  const fromHash = /^#pr-(\d+)$/.exec(url.hash);
  return fromHash ? Number(fromHash[1]) : null;
}

/** The pull requests before and after one in the list's order, for the way to the neighbours on its page. */
export function neighbours(board: readonly BoardEntry[], pullRequest: number): { previous: number | null; next: number | null } {
  const at = board.findIndex((e) => e.pullRequestId === pullRequest);
  if (at < 0) return { previous: null, next: null };
  return { previous: board[at - 1]?.pullRequestId ?? null, next: board[at + 1]?.pullRequestId ?? null };
}
