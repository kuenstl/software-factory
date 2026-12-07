<script lang="ts">
  import { page } from '$app/state';
  import Icon from '#lib/components/Icon.svelte';
</script>

<svelte:head><title>Error · Software Factory</title></svelte:head>

<header class="page-head">
  <h1>{page.status === 404 ? 'Not found' : 'Something went wrong'}</h1>
</header>
<p class="notice"><Icon name="alert" /><span>{page.error?.message}</span></p>
