// The one way the UI talks to the backend: JSON under /api (REQ-019, REQ-020).

/** Required on every write; the API refuses a write without it (REQ-019 AC3). */
export const REQUEST_HEADER = 'X-Factory-Request';

/** A refusal of the API, with the reason from its problem details (REQ-019 AC4). */
export class ApiError extends Error {
  constructor(
    readonly status: number,
    message: string
  ) {
    super(message);
    this.name = 'ApiError';
  }
}

type Fetch = typeof fetch;

/** Reads JSON from the API. */
export async function get<T>(path: string, fetcher: Fetch = fetch): Promise<T> {
  const response = await fetcher(`/api${path}`, { headers: { Accept: 'application/json' } });
  return read<T>(response);
}

/** Writes to the API: always with the request header, the body as JSON. */
export async function send<T>(method: 'POST' | 'PUT' | 'DELETE', path: string, body?: unknown, fetcher: Fetch = fetch): Promise<T> {
  const headers: Record<string, string> = { Accept: 'application/json', [REQUEST_HEADER]: '1' };
  if (body !== undefined) {
    headers['Content-Type'] = 'application/json';
  }

  const response = await fetcher(`/api${path}`, { method, headers, body: body === undefined ? undefined : JSON.stringify(body) });
  return read<T>(response);
}

/** The JSON of a successful answer; `undefined` for one without a body, such as 204 No Content. */
async function read<T>(response: Response): Promise<T> {
  if (response.ok) {
    const text = await response.text();
    return (text === '' ? undefined : JSON.parse(text)) as T;
  }

  throw new ApiError(response.status, await reason(response));
}

/** The detail of a problem-details body, else its title, else the status. */
async function reason(response: Response): Promise<string> {
  try {
    const problem = (await response.json()) as { title?: string; detail?: string };
    return problem.detail || problem.title || statusText(response);
  } catch {
    return statusText(response);
  }
}

function statusText(response: Response): string {
  if (response.status === 401) {
    return 'You are not signed in.';
  }

  return `The factory answered ${response.status}${response.statusText ? ' ' + response.statusText : ''}.`;
}

/** What a page shows when a request did not reach the backend (REQ-020 AC2). */
export const UNREACHABLE = 'The factory cannot be reached. Is the backend running?';

/** Whether a request failed before the backend answered: fetch rejects with a TypeError then. */
export function isUnreachable(e: unknown): boolean {
  return e instanceof TypeError;
}

/**
 * Runs a write for a page: `null` when it was done, else the reason the API or the network gave,
 * for the page to show next to the form (REQ-020 AC2). An answer that is not JSON names itself;
 * any other error is a bug and is thrown on.
 */
export async function attempt(write: () => Promise<unknown>): Promise<string | null> {
  try {
    await write();
    return null;
  } catch (e) {
    if (e instanceof ApiError) {
      return e.message;
    }

    if (isUnreachable(e)) {
      return UNREACHABLE;
    }

    if (e instanceof SyntaxError) {
      return 'The factory answered, but not with JSON. Is a proxy in between?';
    }

    throw e;
  }
}
