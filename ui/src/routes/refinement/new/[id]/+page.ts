import { get } from '#lib/api.ts';
import { areaKey } from '#lib/live.ts';
import { loadOrFail } from '#lib/load.ts';
import type { RefinementView } from '#lib/types.ts';
import type { PageLoad } from './$types';

// A new feature without a Jira ticket (REQ-037 AC7).
export const load: PageLoad = async ({ fetch, params, depends }) => {
  depends(areaKey('tickets'), areaKey('refinements'));
  return { view: await loadOrFail(() => get<RefinementView>(`/refinements/new/${encodeURIComponent(params.id)}`, fetch)) };
};
