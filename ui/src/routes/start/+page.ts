import { get } from '#lib/api.ts';
import { areaKey } from '#lib/live.ts';
import { loadOrFail } from '#lib/load.ts';
import type { Health } from '#lib/types.ts';
import { error } from '@sveltejs/kit';
import type { PageLoad } from './$types';

// Getting started (REQ-036): the setup checks from /api/health; the first ticket from the overview,
// which the layout has read already. The ticket sync follows the tickets (REQ-030).
export const load: PageLoad = async ({ fetch, parent, depends }) => {
  depends(areaKey('tickets'));
  const [health, { overview, problem }] = await Promise.all([loadOrFail(() => get<Health>('/health', fetch)), parent()]);
  if (!overview) {
    error(problem?.status || 502, problem?.message ?? 'The overview could not be read.');
  }

  return { health, overview };
};
