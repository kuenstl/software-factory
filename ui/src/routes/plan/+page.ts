import { get } from '#lib/api.ts';
import { areaKey } from '#lib/live.ts';
import { loadOrFail } from '#lib/load.ts';
import type { PlanRow } from '#lib/types.ts';
import type { PageLoad } from './$types';

export const load: PageLoad = async ({ fetch, depends }) => {
  depends(areaKey('tickets'), areaKey('refinements'), areaKey('plans'));
  return { plans: await loadOrFail(() => get<PlanRow[]>('/plans', fetch)) };
};
