import { ApiError, get } from './api.ts';
import type { Me, Overview } from './types.ts';

/** What every page's frame shows: who is signed in and the navigation counts, or why they are missing. */
export interface Shell {
  me: Me | null;
  overview: Overview | null;
  /** Why the frame could not be read, e.g. "You are not signed in." (REQ-020 AC2). */
  problem: { status: number; message: string } | null;
}

/**
 * Reads the frame of every page. Never throws: SvelteKit cannot show the UI's error page when the
 * root layout's own load fails, so a refusal becomes data the layout shows in its frame.
 */
export async function loadShell(fetcher: typeof fetch): Promise<Shell> {
  try {
    const [me, overview] = await Promise.all([get<Me>('/me', fetcher), get<Overview>('/overview', fetcher)]);
    return { me, overview, problem: null };
  } catch (e) {
    const problem = e instanceof ApiError
      ? { status: e.status, message: e.message }
      : { status: 0, message: 'The factory cannot be reached. Is the backend running?' };
    return { me: null, overview: null, problem };
  }
}
