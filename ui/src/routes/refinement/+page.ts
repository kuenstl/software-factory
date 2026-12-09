import { get } from '#lib/api.ts';
import { areaKey } from '#lib/live.ts';
import { loadOrFail } from '#lib/load.ts';
import type { TicketRow } from '#lib/types.ts';
import type { PageLoad } from './$types';

export const load: PageLoad = async ({ fetch, depends }) => {
  depends(areaKey('tickets'), areaKey('refinements'));
  return { tickets: await loadOrFail(() => get<TicketRow[]>('/refinements', fetch)) };
};
