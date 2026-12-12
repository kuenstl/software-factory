import { error } from '@sveltejs/kit';
import { ApiError } from './api';

/** Runs an API read for a page's load function; a refusal becomes the error page with its reason. */
export async function loadOrFail<T>(read: () => Promise<T>): Promise<T> {
  try {
    return await read();
  } catch (e) {
    if (e instanceof ApiError) {
      error(e.status, e.message);
    }

    throw e;
  }
}

/**
 * The `?from=<id>` of a list page that reaches back further than its latest page (REQ-006 AC1, REQ-009 AC2),
 * passed on to the API; empty without one or when it is not a whole number.
 */
export function fromQuery(url: URL): string {
  const from = url.searchParams.get('from');
  return from !== null && /^\d+$/.test(from) ? `?from=${from}` : '';
}
