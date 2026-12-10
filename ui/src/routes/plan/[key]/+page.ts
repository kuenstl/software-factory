import { get } from '#lib/api.ts';
import { areaKey } from '#lib/live.ts';
import { loadOrFail } from '#lib/load.ts';
import type { PlanView } from '#lib/types.ts';
import type { PageLoad } from './$types';

export const load: PageLoad = async ({ fetch, params, depends }) => {
  depends(areaKey('tickets'), areaKey('refinements'), areaKey('plans'));
  return { view: await loadOrFail(() => get<PlanView>(`/plans/${encodeURIComponent(params.key)}`, fetch)) };
};
