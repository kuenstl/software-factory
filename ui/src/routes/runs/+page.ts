import { get } from '#lib/api.ts';
import { areaKey } from '#lib/live.ts';
import { loadOrFail } from '#lib/load.ts';
import type { Planner } from '#lib/types.ts';
import type { PageLoad } from './$types';

export const load: PageLoad = async ({ fetch, depends }) => {
  depends(areaKey('tickets'), areaKey('refinements'), areaKey('plans'), areaKey('runs'));
  return { planner: await loadOrFail(() => get<Planner>('/runs/planner', fetch)) };
};
