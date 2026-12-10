<script lang="ts">
  import { base } from '#lib/paths.ts';
  import { planAction, planLabel, tally } from '#lib/format.ts';
  import type { PageData } from './$types';

  let { data }: { data: PageData } = $props();
  const open = $derived(data.plans.filter((p) => p.state !== 'Approved').length);
</script>

<svelte:head><title>Plan · Software Factory</title></svelte:head>

<header class="page-head">
  <div class="page-title">
    <h1>Plan</h1>
    <span class="tally">{tally(open, 'to plan', 'to plan')}</span>
  </div>
  <p class="lead">Research the code, then plan the tasks of each approved spec. Code checks the plan first; you approve it. Only a planned ticket can start a run.</p>
</header>

{#if data.plans.length === 0}
  <p class="panel empty-line">No approved spec yet. <a href="{base()}/refinement">Refine a ticket</a> first.</p>
{:else}
  <div class="table-wrap">
    <table class="table stack" id="plans">
      <thead><tr><th>Key</th><th>Summary</th><th>Plan</th><th>Checks</th><th></th></tr></thead>
      <tbody>
        {#each data.plans as row (row.ticketKey)}
          <tr>
            <td class="key">{row.ticketKey}</td>
            <td>{row.summary}</td>
            <td><span class="state" class:filled={row.state === 'Approved'}>{planLabel(row)}</span></td>
            <td class="num" data-label="Checks">{row.planId === null ? '–' : `${row.checksMet} of ${row.checks}`}</td>
            <td class="num"><a class="button" href="{base()}/plan/{encodeURIComponent(row.ticketKey)}">{planAction(row)}</a></td>
          </tr>
        {/each}
      </tbody>
    </table>
  </div>
  <div class="actions">
    <a class="button" href="{base()}/runs">Start runs</a>
  </div>
{/if}
