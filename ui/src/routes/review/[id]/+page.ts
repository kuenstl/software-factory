import { error } from '@sveltejs/kit';
import { get } from '#lib/api.ts';
import { areaKey } from '#lib/live.ts';
import { loadOrFail } from '#lib/load.ts';
import type { BoardEntry } from '#lib/types.ts';
import type { PageLoad } from './$types';

// One pull request's review (REQ-026 AC14, ADR-jy5y). The whole board is read: the runs of the same
// ticket fold repeated hunks (AC11), and the neighbours in the list's order are linked.
export const load: PageLoad = async ({ fetch, params, depends }) => {
  depends(areaKey('runs'), areaKey('reviews'));
  const board = await loadOrFail(() => get<BoardEntry[]>('/review', fetch));
  const id = Number(params.id);
  if (!/^\d+$/.test(params.id) || !board.some((e) => e.pullRequestId === id)) {
    error(404, `Pull request #${params.id} is not an open factory pull request.`);
  }

  return { board, id };
};
