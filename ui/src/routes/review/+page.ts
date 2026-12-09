import { get } from '#lib/api.ts';
import { areaKey } from '#lib/live.ts';
import { loadOrFail } from '#lib/load.ts';
import type { BoardEntry } from '#lib/types.ts';
import type { PageLoad } from './$types';

export const load: PageLoad = async ({ fetch, depends }) => {
  depends(areaKey('runs'), areaKey('reviews'));
  return { board: await loadOrFail(() => get<BoardEntry[]>('/review', fetch)) };
};
