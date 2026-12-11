<script lang="ts">
  import RefinementChat from '#lib/components/RefinementChat.svelte';
  import type { PageData } from './$types';

  let { data }: { data: PageData } = $props();
</script>

<RefinementChat view={data.view} />
