// The UI's pages and the navigation's notion of the current page (REQ-020).

/**
 * The link for an API page route such as `refinement/ACME-101` or `health`.
 */
export function pageHref(page: string, base: string): string {
  return `${base}/${page.replace(/^\/+/, '')}`;
}

/** The route of each workflow stage in the navigation, by the API's stage number (Factory.Core Stage: Refine = 1). */
const STAGE_PAGES: Readonly<Record<number, string>> = { 1: 'refinement', 2: 'plan', 3: 'implementation', 4: 'review' };

/** The page of a workflow stage; the overview for a stage this UI does not know. */
export function stagePage(stage: number): string {
  return STAGE_PAGES[stage] ?? '';
}

/** Whether the navigation link of `page` is the current page at `pathname`. */
export function isCurrent(page: string, pathname: string, base: string): boolean {
  const current = pathname.startsWith(base) ? pathname.slice(base.length).replace(/^\/+|\/+$/g, '') : pathname;
  return page === '' ? current === '' : current === page || current.startsWith(page + '/');
}

/** The list pages' names when the navigation's counts are missing; the same names the API gives the stages. */
const SECTION_NAMES: Readonly<Record<string, string>> = { refinement: 'Refine', plan: 'Plan', implementation: 'Implementation', review: 'Review' };

/**
 * The name of a list page such as `plan`, as the navigation shows it: the API's name of the stage
 * whose page it is, else the UI's own (REQ-020 AC8).
 */
export function sectionName(section: string, stages: readonly { stage: number; name: string }[] = []): string {
  return stages.find((s) => stagePage(s.stage) === section)?.name ?? SECTION_NAMES[section] ?? section;
}
