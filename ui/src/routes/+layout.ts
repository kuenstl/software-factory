import { adoptToken } from '#lib/api.ts';
import { areaKey } from '#lib/live.ts';
import { loadShell } from '#lib/shell.ts';
import type { LayoutLoad } from './$types';

// A single-page app (ADR-0019): rendered in the browser only, every route falls back to index.html.
export const ssr = false;
export const prerender = false;

// Desktop hosting (ADR-0030): keep the token the app put in the address, and take it out of the address bar.
if (typeof window !== 'undefined') {
  const clean = adoptToken(new URL(window.location.href));
  if (clean) {
    window.history.replaceState(window.history.state, '', clean);
  }
}

// The navigation shows the open items per stage; reading url.pathname loads them again on every page change.
// loadShell never throws, so a refusal is shown inside the frame, not on SvelteKit's bare fallback page.
// The counts follow the areas they are made of (REQ-030).
export const load: LayoutLoad = async ({ fetch, url, depends }) => {
  void url.pathname;
  depends(areaKey('tickets'), areaKey('refinements'), areaKey('runs'), areaKey('reviews'));
  return loadShell(fetch);
};
