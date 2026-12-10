<script lang="ts">
  import { base } from '#lib/paths.ts';
  import Icon from '#lib/components/Icon.svelte';
  import { refinementName, tally } from '#lib/format.ts';
  import { pageHref } from '#lib/routes.ts';
  import type { PageData } from './$types';

  let { data }: { data: PageData } = $props();
  const items = $derived(data.overview.items);
  const tickets = $derived(data.overview.tickets);
</script>

<svelte:head><title>Needs you · Software Factory</title></svelte:head>

<header class="page-head">
  <div class="page-title">
    <h1>Needs you</h1>
    <span class="tally">{tally(items.length, 'open', 'open')}</span>
  </div>
  <p class="lead">What waits for a person, in the order of the factory's work: refine, plan, implement (read the morning report), review.</p>
</header>

{#if items.length === 0}
  <p class="empty"><Icon name="check" /><span>Nothing needs you right now.</span></p>
{:else}
  <ol class="inbox" id="inbox">
    {#each items as item, i (i)}
      <li class:config={item.kind === 'FixConfiguration'} data-kind={item.kind}>
        <span class="stage" title={item.stage === null ? 'Factory configuration' : `Stage ${item.stageNumeral}`}>{item.stageNumeral}</span>
        <span class="what">
          <span class="subject">{item.subject}</span>
          <span class="detail">{item.detail}</span>
        </span>
        <a class="button" class:primary={item.kind === 'FixConfiguration'} href={pageHref(item.page, base())}>{item.action}</a>
      </li>
    {/each}
  </ol>
{/if}

<section aria-labelledby="tickets-heading">
  <div class="section-head">
    <h2 id="tickets-heading">Tickets</h2>
    <span class="tally">{tally(tickets.length, 'ticket', 'tickets')}</span>
  </div>
  <div class="table-wrap">
    <table class="table stack" id="tickets">
      <thead><tr><th>Key</th><th>Summary</th><th>Jira status</th><th>Refinement</th><th class="num">Criteria</th></tr></thead>
      <tbody>
        {#each tickets as ticket (ticket.key)}
          <tr>
            <td class="key">{ticket.key}</td>
            <td>{ticket.summary}</td>
            <td data-label="Jira">{ticket.jiraStatus}</td>
            <td><span class="state" class:filled={ticket.refinement === 'Approved'}>{refinementName(ticket.refinement)}</span></td>
            <td class="num" data-label="Criteria">{ticket.criteria}</td>
          </tr>
        {/each}
      </tbody>
    </table>
  </div>
</section>
