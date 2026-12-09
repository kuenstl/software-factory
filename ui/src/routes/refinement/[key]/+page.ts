import { get } from '#lib/api.ts';
import { areaKey } from '#lib/live.ts';
import { loadOrFail } from '#lib/load.ts';
import type { RefinementView } from '#lib/types.ts';
import type { PageLoad } from './$types';

export const load: PageLoad = async ({ fetch, params, depends }) => {
  depends(areaKey('tickets'), areaKey('refinements'));
  return { view: await loadOrFail(() => get<RefinementView>(`/refinements/${encodeURIComponent(params.key)}`, fetch)) };
};
