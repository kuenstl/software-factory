<script lang="ts">
  import { goto } from '$app/navigation';
  import { base } from '#lib/paths.ts';
  import Icon from '#lib/components/Icon.svelte';
  import { firstTicketSteps, hideNotice, setupChecks, stateClass, stateWord } from '#lib/onboarding.ts';
  import { browserStore } from '#lib/review-marks.ts';
  import { pageHref, stagePage } from '#lib/routes.ts';
  import type { PageData } from './$types';

  let { data }: { data: PageData } = $props();
  const checks = $derived(setupChecks(data.health));
  const done = $derived(checks.filter((c) => c.state === 'done').length);
  const steps = $derived(firstTicketSteps(data.overview, stagePage));
  const demo = $derived(data.health.mode === 'Demo');

  function finish() {
    hideNotice(browserStore());
    void goto(`${base()}/`);
  }
</script>

<svelte:head><title>Getting started · Software Factory</title></svelte:head>

<header class="page-head">
  <h1>Getting started</h1>
  <p class="lead">Check that the setup works, then take one ticket through the four stages. The factory works on it overnight; you decide at both ends.</p>
</header>

<section aria-labelledby="setup-heading">
  <div class="section-head">
    <h2 id="setup-heading">Setup</h2>
    <span class="tally" id="setup-tally">{done} of {checks.length} done</span>
  </div>
  <p class="notice" id="setup-mode">
    <Icon name="info" />
    {#if demo}
      <span><strong>Demo mode.</strong> Jira, source control and the build server are in-memory fakes, and a canned agent does the work. Nothing leaves this machine.</span>
    {:else}
      <span><strong>{data.health.mode} mode.</strong> The factory works on {data.health.jira}, {data.health.sourceControl} and {data.health.buildServer}.</span>
    {/if}
  </p>
  <ol class="checklist panel" id="setup-checks">
    {#each checks as check (check.name)}
      <li class:problem={check.state === 'problem'}>
        <span class="state {stateClass(check.state)}">{stateWord(check.state)}</span>
        <span class="what">
          <span class="name">{check.name}</span>
          <span class="detail">{check.detail}</span>
        </span>
      </li>
    {/each}
  </ol>
  {#if done < checks.length}
    <p class="setup-fix">
      <a class="button primary" href={pageHref('health', base())}>Open health &amp; settings</a>
      <span>Fix what is marked before the first night. A change to <code>factory/</code> needs a commit; a token needs <code>secrets set</code> and a restart.</span>
    </p>
  {/if}
</section>

<section aria-labelledby="first-heading">
  <h2 id="first-heading">Your first ticket</h2>
  <ol class="inbox" id="first-ticket">
    {#each steps as step (step.stage)}
      <li>
        <span class="stage" title="Stage {step.numeral}">{step.numeral}</span>
        <span class="what">
          <span class="name">{step.name}</span>
          <span class="detail">{step.task}</span>
        </span>
        <a class="button" href={pageHref(step.page, base())}>{step.action}</a>
      </li>
    {/each}
  </ol>
  <p class="hint">The agents never hold a token and never push: the factory pushes, comments and opens pull requests for them, and the audit log records each write.</p>
</section>

<div class="actions">
  <button type="button" class="button primary" onclick={finish}>Go to Needs you</button>
</div>

<style>
  .checklist { list-style: none; margin: 0; padding: 0; overflow: hidden; }
  .checklist li {
    display: grid;
    grid-template-columns: 6.5rem minmax(0, 1fr);
    align-items: baseline;
    gap: 0.25rem 1rem;
    padding: 0.875rem 1rem 0.875rem 1.125rem;
  }
  .checklist li + li { border-top: 1px solid var(--border); }
  .checklist li.problem { background: var(--critical-soft); }
  .what { display: flex; flex-wrap: wrap; align-items: baseline; gap: 0.125rem 1rem; min-width: 0; }
  .name { font-weight: 600; flex: 0 0 12rem; }
  .detail { color: var(--muted); flex: 1 1 16rem; min-width: 0; overflow-wrap: anywhere; }
  .checklist li.problem .detail { color: var(--critical); }
  .inbox .name { flex-basis: 9rem; }
  .setup-fix { display: flex; flex-wrap: wrap; align-items: center; gap: 0.75rem 1rem; margin: 0; color: var(--muted); }
  .hint { max-width: 48rem; }
  .actions { display: flex; justify-content: flex-start; }

  @media (max-width: 860px) {
    .checklist li { grid-template-columns: minmax(0, 1fr); padding: 0.875rem 1rem; }
    .what { flex-direction: column; gap: 0.125rem; }
    .what .name, .what .detail { flex: none; }
  }
</style>
