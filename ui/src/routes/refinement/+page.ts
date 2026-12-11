import { get } from '#lib/api.ts';
import { areaKey } from '#lib/live.ts';
import { loadOrFail } from '#lib/load.ts';
import type { NewFeatureRow, TicketRow } from '#lib/types.ts';
import type { PageLoad } from './$types';

export const load: PageLoad = async ({ fetch, depends }) => {
  depends(areaKey('tickets'), areaKey('refinements'));
  const [tickets, features] = await Promise.all([
    loadOrFail(() => get<TicketRow[]>('/refinements', fetch)),
    loadOrFail(() => get<NewFeatureRow[]>('/refinements/new', fetch))
  ]);
  return { tickets, features };
};
