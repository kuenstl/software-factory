import { get } from '#lib/api.ts';
import { areaKey } from '#lib/live.ts';
import { loadOrFail } from '#lib/load.ts';
import type { Metrics, StationReport } from '#lib/types.ts';
import type { PageLoad } from './$types';

// The factory's metrics (REQ-035) with the station times (REQ-023): runs, refinements and reviews feed them.
export const load: PageLoad = async ({ fetch, depends }) => {
  depends(areaKey('refinements'), areaKey('runs'), areaKey('reviews'));
  const [metrics, report] = await Promise.all([
    loadOrFail(() => get<Metrics>('/metrics', fetch)),
    loadOrFail(() => get<StationReport>('/stations', fetch))
  ]);
  return { metrics, report };
};
