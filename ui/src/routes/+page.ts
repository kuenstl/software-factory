import type { PageLoad } from './$types';

// The overview is the layout's data: the same read feeds the navigation counts.
export const load: PageLoad = async ({ parent }) => {
  const { overview } = await parent();
  return { overview };
};
