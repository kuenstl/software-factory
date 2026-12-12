import { get } from '#lib/api.ts';
import { areaKey } from '#lib/live.ts';
import { fromQuery, loadOrFail } from '#lib/load.ts';
import type { RunList } from '#lib/types.ts';
import type { PageLoad } from './$types';

// The latest runs, newest first, or with ?from=<run id> every run from that one on (REQ-006 AC1).
export const load: PageLoad = async ({ fetch, depends, url }) => {
  depends(areaKey('runs'));
  return { list: await loadOrFail(() => get<RunList>(`/runs${fromQuery(url)}`, fetch)) };
};
