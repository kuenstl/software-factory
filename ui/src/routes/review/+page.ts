import { redirect } from '@sveltejs/kit';
import { get } from '#lib/api.ts';
import { areaKey } from '#lib/live.ts';
import { loadOrFail } from '#lib/load.ts';
import { pageHref } from '#lib/routes.ts';
import { base } from '#lib/paths.ts';
import { legacyChoice } from '#lib/review-select.ts';
import type { BoardEntry } from '#lib/types.ts';
import type { PageLoad } from './$types';

// The open factory pull requests (REQ-026 AC14, ADR-jy5y). An older address `/review?pr=<id>` goes on to the
// pull request's own page; `#pr-<id>` is not seen here (the anchor is the browser's), the page sends it on.
export const load: PageLoad = async ({ fetch, depends, url }) => {
  const chosen = legacyChoice({ hash: '', searchParams: url.searchParams });
  if (chosen !== null) redirect(307, pageHref(`review/${chosen}`, base()));
  depends(areaKey('runs'), areaKey('reviews'));
  return { board: await loadOrFail(() => get<BoardEntry[]>('/review', fetch)) };
};
