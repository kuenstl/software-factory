import { get } from '#lib/api.ts';
import { loadOrFail } from '#lib/load.ts';
import type { AuditEntry } from '#lib/types.ts';
import type { PageLoad } from './$types';

export const load: PageLoad = async ({ fetch }) => ({ entries: await loadOrFail(() => get<AuditEntry[]>('/audit?limit=200', fetch)) });
