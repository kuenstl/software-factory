import { get } from '#lib/api.ts';
import { loadOrFail } from '#lib/load.ts';
import type { RefinementView } from '#lib/types.ts';
import type { PageLoad } from './$types';

export const load: PageLoad = async ({ fetch, params }) => ({
  view: await loadOrFail(() => get<RefinementView>(`/refinements/${encodeURIComponent(params.key)}`, fetch))
});
