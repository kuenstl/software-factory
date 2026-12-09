import { get } from '#lib/api.ts';
import { areaKey } from '#lib/live.ts';
import { loadOrFail } from '#lib/load.ts';
import type { StationReport } from '#lib/types.ts';
import type { PageLoad } from './$types';

export const load: PageLoad = async ({ fetch, depends }) => {
  depends(areaKey('refinements'), areaKey('runs'), areaKey('reviews'));
  return { report: await loadOrFail(() => get<StationReport>('/stations', fetch)) };
};
