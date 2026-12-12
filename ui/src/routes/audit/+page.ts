import { get } from '#lib/api.ts';
import { areaKey } from '#lib/live.ts';
import { fromQuery, loadOrFail } from '#lib/load.ts';
import type { AuditLog } from '#lib/types.ts';
import type { PageLoad } from './$types';

// The latest 200 entries, or with ?from=<entry id> every entry from that one on (REQ-009 AC2).
export const load: PageLoad = async ({ fetch, depends, url }) => {
  depends(areaKey('audit'));
  return { log: await loadOrFail(() => get<AuditLog>(`/audit${fromQuery(url)}`, fetch)) };
};
