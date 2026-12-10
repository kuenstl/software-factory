// Which pull request the review board shows (REQ-026 AC14, ADR-0044): pure, so it is tested apart from the page.

import type { BoardEntry } from './types';

/** The address of a pull request on the board. */
export function pullRequestHref(reviewPage: string, pullRequest: number): string {
  return `${reviewPage}?pr=${pullRequest}`;
}

/**
 * The pull request the address chooses: `?pr=<id>` first, then `#pr-<id>` of older links, else the
 * first one on the board. A choice that is not open falls back to the first; `null` on an empty board.
 */
export function chosenPullRequest(board: BoardEntry[], url: Pick<URL, 'hash'> & { searchParams: Pick<URLSearchParams, 'get'> }): number | null {
  const open = new Set(board.map((e) => e.pullRequestId));
  const fromQuery = Number(url.searchParams.get('pr') ?? Number.NaN);
  if (open.has(fromQuery)) return fromQuery;

  const fromHash = /^#pr-(\d+)$/.exec(url.hash);
  if (fromHash && open.has(Number(fromHash[1]))) return Number(fromHash[1]);

  return board[0]?.pullRequestId ?? null;
}
