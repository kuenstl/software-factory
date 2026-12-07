import { get } from '#lib/api.ts';
import { loadOrFail } from '#lib/load.ts';
import type { TicketRow } from '#lib/types.ts';
import type { PageLoad } from './$types';

export const load: PageLoad = async ({ fetch }) => ({
  tickets: await loadOrFail(() => get<TicketRow[]>('/refinements', fetch))
});
