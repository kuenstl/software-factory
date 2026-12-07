<script lang="ts">
  import { utcMinute } from '#lib/format.ts';
  import type { PageData } from './$types';

  let { data }: { data: PageData } = $props();
</script>

<svelte:head><title>Audit log · Software Factory</title></svelte:head>

<header class="page-head">
  <h1>Audit log</h1>
  <p class="lead">Who started, approved or posted what, and when. Newest first.</p>
</header>

{#if data.entries.length === 0}
  <p class="empty">No entries yet.</p>
{:else}
  <div class="table-wrap">
    <table class="table stack" id="audit">
      <thead><tr><th>When (UTC)</th><th>Who</th><th>Action</th><th>Target</th><th>Details</th></tr></thead>
      <tbody>
        {#each data.entries as entry, i (i)}
          <tr>
            <td class="when">{utcMinute(entry.at)}</td>
            <td data-label="Who">{entry.actor}</td>
            <td><code>{entry.action}</code></td>
            <td data-label="On">{entry.target}</td>
            <td>{entry.details}</td>
          </tr>
        {/each}
      </tbody>
    </table>
  </div>
{/if}
