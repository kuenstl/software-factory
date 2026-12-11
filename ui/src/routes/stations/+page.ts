import { redirect } from '@sveltejs/kit';
import { base } from '#lib/paths.ts';
import { pageHref } from '#lib/routes.ts';
import type { PageLoad } from './$types';

// The station times are a section of the Metrics page (REQ-023 AC7); old links still arrive there.
export const load: PageLoad = () => {
  redirect(308, `${pageHref('metrics', base())}#stations`);
};
