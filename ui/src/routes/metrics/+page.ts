import { get } from '#lib/api.ts';
import { areaKey } from '#lib/live.ts';
import { loadOrFail } from '#lib/load.ts';
import type { Metrics } from '#lib/types.ts';
import type { PageLoad } from './$types';

// The factory's metrics (REQ-035): runs, refinements and reviews feed them.
export const load: PageLoad = async ({ fetch, depends }) => {
  depends(areaKey('refinements'), areaKey('runs'), areaKey('reviews'));
  return { metrics: await loadOrFail(() => get<Metrics>('/metrics', fetch)) };
};
