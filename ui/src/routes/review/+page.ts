import { get } from '#lib/api.ts';
import { loadOrFail } from '#lib/load.ts';
import type { BoardEntry } from '#lib/types.ts';
import type { PageLoad } from './$types';

export const load: PageLoad = async ({ fetch }) => ({
  board: await loadOrFail(() => get<BoardEntry[]>('/review', fetch))
});
