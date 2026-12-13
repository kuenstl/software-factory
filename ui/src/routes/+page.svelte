<script lang="ts">
  import { page } from '$app/state';
  import { trackerName } from '#lib/tracker.ts';
  // Jira or GitHub Issues (REQ-039 AC10).
  const tracker = $derived(trackerName(page.data.me));
  import { base } from '#lib/paths.ts';
  import Icon from '#lib/components/Icon.svelte';
  import { refinementName, tally } from '#lib/format.ts';
  import { inboxGroups, keyWidth } from '#lib/inbox.ts';
  import { hideNotice, noticeHidden } from '#lib/onboarding.ts';
  import { browserStore } from '#lib/review-marks.ts';
  import { pageHref } from '#lib/routes.ts';
  import type { PageData } from './$types';

  let { data }: { data: PageData } = $props();
  const items = $derived(data.overview.items);
  const tickets = $derived(data.overview.tickets);
  const groups = $derived(inboxGroups(items, data.overview.stages));

  // After the setup the overview points to the getting-started page until the person hides it (REQ-036 AC4).
  const store = browserStore();
  let showStart = $state(!noticeHidden(store));
  function hideStart() {
    hideNotice(store);
    showStart = false;
  }
</script>

<svelte:head><title>Needs you · Software Factory</title></svelte:head>

<header class="page-head">
  <div class="page-title">
    <h1>Needs you</h1>
    <span class="tally">{tally(items.length, 'open', 'open')}</span>
  </div>
  <p class="lead">What waits for a person, by stage in the order of the factory's work: refine, plan, implement (read the runs), review.</p>
</header>

{#if showStart}
  <div class="notice start-notice" id="start-notice">
    <Icon name="flag" />
    <span><strong>New to the factory?</strong> <a href="{base()}/start">Getting started</a> checks the setup and walks your first ticket through the four stages.</span>
    <button type="button" class="hide" onclick={hideStart}>Hide</button>
  </div>
{/if}

{#if items.length === 0}
  <p class="empty"><Icon name="check" /><span>Nothing needs you right now.</span></p>
{:else}
  <!-- One group per stage with items, under a header with the stage's chip, name and count (REQ-016 AC8). -->
  <div class="inbox grouped" id="inbox" style="--key: {keyWidth(items)}ch">
    {#each groups as group (group.stage)}
      {@const id = `inbox-${group.stage ?? 'factory'}`}
      <section class="inbox-group" class:config={group.stage === null} aria-labelledby={id}>
        <h2 class="inbox-head" {id}>
          <span class="stage" aria-hidden="true">{group.numeral}</span>
          <span>{group.name}</span>
          <span class="count">{group.items.length}</span>
        </h2>
        <ol>
          {#each group.items as item, i (i)}
            <li class:config={item.stage === null} data-kind={item.kind}>
              <span class="what">
                <!-- The column keeps the mono font, so its width in ch matches the keys; a folded row names its count in sans. -->
                <span class="subject">{#if item.kind === 'ChooseTicket'}<span class="summary">{item.subject}</span>{:else}{item.subject}{/if}</span>
                <span class="detail">{item.detail}</span>
              </span>
              <a class="button" class:primary={item.kind === 'FixConfiguration'} href={pageHref(item.page, base())}>{item.action}</a>
            </li>
          {/each}
        </ol>
      </section>
    {/each}
  </div>
{/if}

<section aria-labelledby="tickets-heading">
  <div class="section-head">
    <h2 id="tickets-heading">Tickets</h2>
    <span class="tally">{tally(tickets.length, 'ticket', 'tickets')}</span>
  </div>
  <div class="table-wrap">
    <table class="table stack" id="tickets">
      <thead><tr><th>Key</th><th>Summary</th><th>{tracker} status</th><th>Refinement</th><th class="num">Criteria</th></tr></thead>
      <tbody>
        {#each tickets as ticket (ticket.key)}
          <tr>
            <td class="key">{ticket.key}</td>
            <td>{ticket.summary}</td>
            <td data-label={tracker}>{ticket.jiraStatus}</td>
            <td><span class="state" class:filled={ticket.refinement === 'Approved'}>{refinementName(ticket.refinement)}</span></td>
            <td class="num" data-label="Criteria">{ticket.criteria}</td>
          </tr>
        {/each}
      </tbody>
    </table>
  </div>
</section>

<style>
  .start-notice .hide {
    margin-left: auto;
    padding: 0.125rem 0.5rem;
    border: 0;
    border-radius: var(--radius-sm);
    background: none;
    color: var(--muted);
    font: inherit;
    font-size: var(--text-sm);
    font-weight: 500;
    min-height: 2rem;
    cursor: pointer;
  }
  .start-notice .hide:hover { background: var(--surface-hover); color: var(--text); }
  @media (max-width: 860px) { .start-notice .hide { min-height: 2.5rem; padding-inline: 0.75rem; } }
</style>
