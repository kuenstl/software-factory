import { error } from '@sveltejs/kit';
import { ApiError, isUnreachable, UNREACHABLE } from './api';

/**
 * Runs an API read for a page's load function; a refusal becomes the error page with its reason,
 * a backend that cannot be reached a 503 that says so (REQ-020 AC2).
 */
export async function loadOrFail<T>(read: () => Promise<T>): Promise<T> {
  try {
    return await read();
  } catch (e) {
    if (e instanceof ApiError) {
      error(e.status, e.message);
    }

    if (isUnreachable(e)) {
      error(503, UNREACHABLE);
    }

    throw e;
  }
}
