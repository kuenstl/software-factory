import { get } from '#lib/api.ts';
import { areaKey } from '#lib/live.ts';
import { loadOrFail } from '#lib/load.ts';
import type { RunDetail } from '#lib/types.ts';
import type { PageLoad } from './$types';

// One run: what it did and why it stopped (REQ-006 AC9), and while it runs what it is doing (AC11).
export const load: PageLoad = async ({ fetch, params, depends }) => {
  depends(areaKey('runs'));
  depends(areaKey('progress'));
  return { detail: await loadOrFail(() => get<RunDetail>(`/runs/${encodeURIComponent(params.id)}`, fetch)) };
};
