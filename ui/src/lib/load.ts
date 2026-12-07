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
