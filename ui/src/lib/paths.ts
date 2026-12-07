import { resolve } from '$app/paths';

/**
 * The UI's base path without a trailing slash, e.g. "/ui" (ADR-0022). A function: SvelteKit
 * knows the base only once the app has started, not when this module loads.
 */
export function base(): string {
  return resolve('/').replace(/\/$/, '');
}
