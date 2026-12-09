import { get } from '#lib/api.ts';
import { areaKey } from '#lib/live.ts';
import { loadOrFail } from '#lib/load.ts';
import type { MorningReport } from '#lib/types.ts';
import type { PageLoad } from './$types';

// /morning-report is last night; /morning-report/2026-12-07 a given night.
export const load: PageLoad = async ({ fetch, params, depends }) => {
  depends(areaKey('runs'));
  const query = params.night ? `?night=${encodeURIComponent(params.night)}` : '';
  return { report: await loadOrFail(() => get<MorningReport>(`/morning-report${query}`, fetch)) };
};
