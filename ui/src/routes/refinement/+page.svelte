<script lang="ts">
  import { page } from '$app/state';
  import { trackerName } from '#lib/tracker.ts';
  // Jira or GitHub Issues (REQ-039 AC10).
  const tracker = $derived(trackerName(page.data.me));
  import { base } from '#lib/paths.ts';
  import { refinementAction, refinementLabel, tally } from '#lib/format.ts';
  import type { PageData } from './$types';

  let { data }: { data: PageData } = $props();
  const open = $derived(data.tickets.filter((t) => t.refinement !== 'Approved').length + data.features.length);
</script>

<svelte:head><title>Refine · Software Factory</title></svelte:head>

<header class="page-head">
  <div class="page-title">
    <h1>Refine</h1>
    <span class="tally">{tally(open, 'to refine', 'to refine')}</span>
  </div>
  <p class="lead">Turn a {tracker} ticket, or a new idea, into an approved spec, hidden scenarios and agent-sized sub-tasks. The agent asks before it writes.</p>
  <div class="actions">
    <a class="button" id="new-feature" href="{base()}/refinement/new">New feature</a>
  </div>
</header>

{#if data.features.length > 0}
  <section aria-labelledby="features-heading">
    <div class="section-head">
      <h2 id="features-heading">New features</h2>
      <span class="tally">{tally(data.features.length, `not in ${tracker} yet`, `not in ${tracker} yet`)}</span>
    </div>
    <div class="table-wrap">
      <table class="table stack" id="new-features">
        <thead><tr><th>Summary</th><th>Refinement</th><th></th></tr></thead>
        <tbody>
          {#each data.features as feature (feature.id)}
            <tr>
              <td>{feature.summary}</td>
              <td><span class="state">{refinementLabel(feature.state)}</span></td>
              <td class="num"><a class="button" href="{base()}/refinement/new/{feature.id}">{refinementAction(feature.state)}</a></td>
            </tr>
          {/each}
        </tbody>
      </table>
    </div>
  </section>
{/if}

<div class="table-wrap">
  <table class="table stack" id="refinements">
    <thead><tr><th>Key</th><th>Summary</th><th>Refinement</th><th></th></tr></thead>
    <tbody>
      {#each data.tickets as ticket (ticket.key)}
        <tr>
          <td class="key">{ticket.key}</td>
          <td>{ticket.summary}</td>
          <td><span class="state" class:filled={ticket.refinement === 'Approved'}>{refinementLabel(ticket.refinement)}</span></td>
          <td class="num"><a class="button" href="{base()}/refinement/{encodeURIComponent(ticket.key)}">{refinementAction(ticket.refinement)}</a></td>
        </tr>
      {/each}
    </tbody>
  </table>
</div>
