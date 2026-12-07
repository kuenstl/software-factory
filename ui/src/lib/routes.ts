// Which pages the Svelte UI has. While the migration runs (ADR-0019), a page it does not have
// yet is the Blazor page at the same route outside the UI's base path (REQ-020 AC5).

/** First path segments of the pages this UI has; '' is the overview. */
export const PORTED_PAGES: readonly string[] = ['', 'refinement', 'runs', 'morning-report', 'review', 'stations', 'health', 'audit'];

/**
 * The link for an API page route such as `refinement/ACME-101` or `health`:
 * inside the UI when it has the page, else the Blazor page.
 */
export function pageHref(page: string, base: string): string {
  const path = page.replace(/^\/+/, '');
  const first = path.split('/')[0];
  return PORTED_PAGES.includes(first) ? `${base}/${path}` : `/${path}`;
}

/** The route of each workflow stage in the navigation, by the API's stage number (Factory.Core Stage: Refine = 1). */
const STAGE_PAGES: Readonly<Record<number, string>> = { 1: 'refinement', 2: 'runs', 3: 'morning-report', 4: 'review' };

/** The page of a workflow stage; the overview for a stage this UI does not know. */
export function stagePage(stage: number): string {
  return STAGE_PAGES[stage] ?? '';
}

/** Whether the navigation link of `page` is the current page at `pathname`. */
export function isCurrent(page: string, pathname: string, base: string): boolean {
  const current = pathname.startsWith(base) ? pathname.slice(base.length).replace(/^\/+|\/+$/g, '') : pathname;
  return page === '' ? current === '' : current === page || current.startsWith(page + '/');
}
