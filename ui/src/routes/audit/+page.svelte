<script lang="ts">
  import { utcMinute } from '#lib/format.ts';
  import { pageHref } from '#lib/routes.ts';
  import { base } from '#lib/paths.ts';
  import type { PageData } from './$types';

  let { data }: { data: PageData } = $props();
  const entries = $derived(data.log.entries);
</script>

<svelte:head><title>Audit log · Software Factory</title></svelte:head>

<header class="page-head">
  <h1>Audit log</h1>
  <p class="lead">Who started, approved or posted what, and when. Newest first.</p>
</header>

{#if entries.length === 0}
  <p class="empty">No entries yet.</p>
{:else}
  <div class="table-wrap">
    <table class="table stack audit" id="audit">
      <colgroup><col class="when-col" /><col class="actor-col" /><col class="action-col" /><col /></colgroup>
      <thead><tr><th>When (UTC)</th><th>Who</th><th>Action and target</th><th>Details</th></tr></thead>
      <tbody>
        {#each entries as entry (entry.id)}
          <tr>
            <td class="when">{utcMinute(entry.at)}</td>
            <td class="actor" data-label="Who">{entry.actor}</td>
            <td class="action"><code>{entry.action}</code> <span class="target">{entry.target}</span></td>
            <td class="details">{entry.details}</td>
          </tr>
        {/each}
      </tbody>
    </table>
  </div>
  {#if data.log.older !== null}
    <p class="load-older">
      <a class="button" id="load-older" href="{pageHref('audit', base())}?from={data.log.older}" data-sveltekit-noscroll data-sveltekit-keepfocus>Load older entries</a>
    </p>
  {/if}
{/if}
