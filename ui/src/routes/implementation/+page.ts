import { get } from '#lib/api.ts';
import { areaKey } from '#lib/live.ts';
import { loadOrFail } from '#lib/load.ts';
import type { RunList } from '#lib/types.ts';
import type { PageLoad } from './$types';

// The latest runs, newest first (REQ-006).
export const load: PageLoad = async ({ fetch, depends }) => {
  depends(areaKey('runs'));
  return { list: await loadOrFail(() => get<RunList>('/runs', fetch)) };
};
