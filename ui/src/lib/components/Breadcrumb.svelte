<!-- The way back from a page below a list page to its list (REQ-020 AC8): "Plan › ACME-101". -->
<script lang="ts">
  import { page } from '$app/state';
  import { base } from '#lib/paths.ts';
  import { pageHref, sectionName } from '#lib/routes.ts';

  /**
   * section: the list page's route, e.g. `plan`.
   * current: what this page shows, e.g. the ticket key; text only.
   */
  let { section, current }: { section: string; current: string } = $props();
</script>

<nav class="breadcrumb" aria-label="Breadcrumb">
  <ol>
    <li><a href={pageHref(section, base())} id="breadcrumb-back">{sectionName(section, page.data.overview?.stages ?? [])}</a></li>
    <li aria-current="page">{current}</li>
  </ol>
</nav>
