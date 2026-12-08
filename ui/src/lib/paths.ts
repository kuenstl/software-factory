import { resolve } from '$app/paths';

/**
 * The UI's base path without a trailing slash: "" at the root (ADR-0028). A function: SvelteKit
 * knows the base only once the app has started, not when this module loads.
 */
export function base(): string {
  return resolve('/').replace(/\/$/, '');
}
