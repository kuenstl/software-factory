import { get } from '#lib/api.ts';
import { loadOrFail } from '#lib/load.ts';
import type { Health } from '#lib/types.ts';
import type { PageLoad } from './$types';

export const load: PageLoad = async ({ fetch }) => ({ health: await loadOrFail(() => get<Health>('/health', fetch)) });
