import { error } from '@sveltejs/kit';
import type { PageLoad } from './$types';

// The overview is the layout's data: the same read feeds the navigation counts. When it is missing
// the layout shows why instead of this page.
export const load: PageLoad = async ({ parent }) => {
  const { overview, problem } = await parent();
  if (!overview) {
    error(problem?.status || 502, problem?.message ?? 'The overview could not be read.');
  }

  return { overview };
};
