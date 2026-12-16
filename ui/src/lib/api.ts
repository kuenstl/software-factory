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

/** Where the desktop backend's token is kept: this window's session storage (REQ-017 AC3, ADR-0030). */
export const TOKEN_KEY = 'factory.token';

type TokenStore = Pick<Storage, 'getItem' | 'setItem'>;

function sessionTokens(): TokenStore | undefined {
  return typeof sessionStorage === 'undefined' ? undefined : sessionStorage;
}

/**
 * Desktop hosting: the app opens the UI at `/#token=<token>`. The token is kept for this window's
 * session and the address without it is returned, for the caller to put in place; `null` when the
 * address carries no token. A fragment never reaches the server or its logs.
 */
export function adoptToken(url: URL, tokens: TokenStore | undefined = sessionTokens()): URL | null {
  const fragment = new URLSearchParams(url.hash.replace(/^#/, ''));
  const token = fragment.get('token');
  if (!token || !tokens) {
    return null;
  }

  tokens.setItem(TOKEN_KEY, token);
  fragment.delete('token');
  const clean = new URL(url);
  clean.hash = fragment.size === 0 ? '' : fragment.toString();
  return clean;
}

/** `Authorization: Bearer <token>` when the desktop backend handed out a token, else nothing. */
export function authorization(tokens: TokenStore | undefined = sessionTokens()): Record<string, string> {
  const token = tokens?.getItem(TOKEN_KEY);
  return token ? { Authorization: `Bearer ${token}` } : {};
}

/** Reads JSON from the API. */
export async function get<T>(path: string, fetcher: Fetch = fetch): Promise<T> {
  const response = await fetcher(`/api${path}`, { headers: { Accept: 'application/json', [REQUEST_HEADER]: '1', ...authorization() } });
  return read<T>(response);
}

/** Reads a file from the API, such as a run's evidence bundle (REQ-j3p3 AC6), with the desktop token when there is one. */
export async function getFile(path: string, fetcher: Fetch = fetch): Promise<Blob> {
  const response = await fetcher(`/api${path}`, { headers: { [REQUEST_HEADER]: '1', ...authorization() } });
  if (!response.ok) {
    throw new ApiError(response.status, await reason(response));
  }

  return response.blob();
}

/** Writes to the API: always with the request header, the body as JSON; `extra` adds headers such as the activity key (ADR-0082). */
export async function send<T>(
  method: 'POST' | 'PUT' | 'DELETE',
  path: string,
  body?: unknown,
  fetcher: Fetch = fetch,
  extra: Record<string, string> = {}
): Promise<T> {
  const headers: Record<string, string> = { Accept: 'application/json', ...extra, [REQUEST_HEADER]: '1', ...authorization() };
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

/**
 * Runs a write for a page: `null` when it was done, else the reason the API or the network gave,
 * for the page to show next to the form (REQ-020 AC2).
 */
export async function attempt(write: () => Promise<unknown>): Promise<string | null> {
  try {
    await write();
    return null;
  } catch (e) {
    return e instanceof ApiError ? e.message : 'The factory cannot be reached. Is the backend running?';
  }
}
