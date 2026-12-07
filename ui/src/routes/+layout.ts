import { loadShell } from '#lib/shell.ts';
import type { LayoutLoad } from './$types';

// A single-page app (ADR-0019): rendered in the browser only, every route falls back to index.html.
export const ssr = false;
export const prerender = false;

// The navigation shows the open items per stage; reading url.pathname loads them again on every page change.
// loadShell never throws, so a refusal is shown inside the frame, not on SvelteKit's bare fallback page.
export const load: LayoutLoad = async ({ fetch, url }) => {
  void url.pathname;
  return loadShell(fetch);
};
