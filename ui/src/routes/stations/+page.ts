import { get } from '#lib/api.ts';
import { loadOrFail } from '#lib/load.ts';
import type { StationReport } from '#lib/types.ts';
import type { PageLoad } from './$types';

export const load: PageLoad = async ({ fetch }) => ({ report: await loadOrFail(() => get<StationReport>('/stations', fetch)) });
