import { get } from '#lib/api.ts';
import { loadOrFail } from '#lib/load.ts';
import type { Me, Overview } from '#lib/types.ts';
import type { LayoutLoad } from './$types';

// A single-page app (ADR-0019): rendered in the browser only, every route falls back to index.html.
export const ssr = false;
export const prerender = false;

// The navigation shows the open items per stage; reading url.pathname loads them again on every page change.
export const load: LayoutLoad = async ({ fetch, url }) => {
  void url.pathname;
  const [me, overview] = await loadOrFail(() => Promise.all([get<Me>('/me', fetch), get<Overview>('/overview', fetch)]));
  return { me, overview };
};
