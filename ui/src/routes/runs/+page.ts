import { get } from '#lib/api.ts';
import { loadOrFail } from '#lib/load.ts';
import type { Planner } from '#lib/types.ts';
import type { PageLoad } from './$types';

export const load: PageLoad = async ({ fetch }) => ({
  planner: await loadOrFail(() => get<Planner>('/runs/planner', fetch))
});
