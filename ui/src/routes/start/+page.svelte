<script lang="ts">
  import { goto } from '$app/navigation';
  import { base } from '#lib/paths.ts';
  import { desktopApp, offersRealMode, offersSetupAgain } from '#lib/desktop.ts';
  import { firstTicketSteps, hideNotice, modeLine, setupChecks, stateClass, stateWord, type Line } from '#lib/onboarding.ts';
  import { browserStore } from '#lib/review-marks.ts';
  import { pageHref, stagePage } from '#lib/routes.ts';
  import type { PageData } from './$types';

  let { data }: { data: PageData } = $props();
  const checks = $derived(setupChecks(data.health));
  const done = $derived(checks.filter((c) => c.state === 'done').length);
  const allDone = $derived(done === checks.length);
  const steps = $derived(firstTicketSteps(data.overview, stagePage));
  // Inside the desktop app, "Switch to real mode" opens the first-run wizard (REQ-017 AC5.6).
  const app = desktopApp();
  const switchable = $derived(offersRealMode(data.health.mode, app));
  // In real mode the wizard opens again from here, not only from the tray (REQ-017 AC5.6).
  const setupAgain = $derived(offersSetupAgain(data.health.mode, app));

  function finish() {
    hideNotice(browserStore());
    void goto(`${base()}/`);
  }
</script>

<svelte:head><title>Getting started · Software Factory</title></svelte:head>

{#snippet line(parts: Line)}{#each parts as part, i (i)}{#if typeof part === 'string'}{part}{:else}<code>{part.code}</code>{/if}{/each}{/snippet}

{#snippet checkList()}
  <ol class="checklist" id="setup-checks">
    {#each checks as check (check.name)}
      <li class:problem={check.state === 'problem'}>
        <span class="name">{check.name}</span>
        <span class="detail">
          <span>{@render line(check.detail)}</span>
          {#if check.fix}<span class="fix">{@render line(check.fix)}</span>{/if}
        </span>
        <span class="state {stateClass(check.state)}">{stateWord(check.state)}</span>
      </li>
    {/each}
  </ol>
{/snippet}

<header class="page-head">
  <h1>Getting started</h1>
  <p class="lead">Check that the setup works, then take one ticket through the four stages. The factory works on it overnight; you decide at both ends.</p>
</header>

<section aria-labelledby="setup-heading">
  <div class="section-head">
    <h2 id="setup-heading">Setup</h2>
    <span class="tally" id="setup-tally">{done} of {checks.length} done</span>
  </div>
  <p class="hint" id="setup-mode">{@render line(modeLine(data.health, app !== null))}</p>
  {#if switchable}
    <p><button type="button" class="button primary" id="switch-to-real" onclick={() => app?.openSetup()}>Switch to real mode</button></p>
  {:else if setupAgain}
    <p><button type="button" class="button" id="setup-again" onclick={() => app?.openSetup()}>Run setup again</button></p>
  {/if}
  {#if allDone}
    <details class="panel setup-summary">
      <summary>
        <span class="state filled">Done</span>
        <span>The setup works: all {checks.length} checks pass.</span>
        <span class="toggle">Show checks</span>
      </summary>
      {@render checkList()}
    </details>
  {:else}
    <div class="panel">{@render checkList()}</div>
    <p class="setup-fix">
      <a class="button" href={pageHref('health', base())}>Open health &amp; settings</a>
      <span>Fix what is marked before the first night.</span>
    </p>
  {/if}
</section>

<section aria-labelledby="first-heading">
  <h2 id="first-heading">Your first ticket</h2>
  <ol class="inbox" id="first-ticket">
    {#each steps as step (step.stage)}
      <li class:current={step.current} class:later={step.link === null} aria-current={step.current ? 'step' : undefined}>
        <span class="stage" title="Stage {step.numeral}">{step.numeral}</span>
        <span class="what">
          <span class="name">{step.name}</span>
          <span class="detail">
            {step.task}
            {#if step.opens}<span class="opens">{step.opens}</span>{/if}
          </span>
        </span>
        {#if step.link}
          <a class="button" class:primary={step.current} href={pageHref(step.link.page, base())}>{step.link.action}</a>
        {/if}
      </li>
    {/each}
  </ol>
  <p class="hint">The agents never hold a token and never push: the factory pushes, comments and opens pull requests for them, and the audit log records each write.</p>
</section>

<div class="actions">
  <button type="button" class="button" onclick={finish}>Go to Needs you</button>
  <span class="hint">and hide the getting-started notice there</span>
</div>

<style>
  .checklist { list-style: none; margin: 0; padding: 0; }
  .checklist li {
    display: grid;
    grid-template-columns: 12rem minmax(0, 1fr) auto;
    align-items: baseline;
    gap: 0.25rem 1rem;
    padding: 0.875rem 1.125rem;
  }
  .checklist li + li, .setup-summary[open] .checklist { border-top: 1px solid var(--border); }
  .checklist li.problem { background: var(--critical-soft); }
  .panel { overflow: hidden; }
  .name { font-weight: 600; }
  .detail { display: flex; flex-direction: column; gap: 0.125rem; color: var(--muted); min-width: 0; overflow-wrap: anywhere; }
  .checklist li.problem .detail { color: var(--critical); }
  .checklist .fix { color: var(--text); }
  .setup-summary summary {
    display: flex;
    flex-wrap: wrap;
    align-items: center;
    gap: 0.25rem 1rem;
    padding: 0.875rem 1.125rem;
    cursor: pointer;
    list-style: none;
  }
  .setup-summary summary::-webkit-details-marker { display: none; }
  .setup-summary .toggle { margin-left: auto; color: var(--muted); font-size: var(--text-sm); font-weight: 500; text-decoration: underline; text-underline-offset: 2px; }
  .setup-summary[open] .toggle { visibility: hidden; }
  .setup-fix { display: flex; flex-wrap: wrap; align-items: center; gap: 0.75rem 1rem; margin: 0; color: var(--muted); }

  .inbox .what { flex-wrap: nowrap; }
  .inbox .name { flex: 0 0 9rem; }
  .inbox .detail { flex: 1 1 16rem; }
  .inbox li .button { min-width: 9.5rem; }
  .inbox li .button.primary { background: var(--accent); border-color: var(--accent); color: var(--on-accent); }
  .inbox li .button.primary:hover { background: var(--accent-hover); border-color: var(--accent-hover); }
  .inbox li.current .stage { background: var(--accent); color: var(--on-accent); }
  .inbox li.later .stage { background: none; color: var(--muted); box-shadow: inset 0 0 0 1.5px var(--border-strong); }
  .inbox li.later .name { color: var(--muted); }
  .opens { color: var(--faint); }
  .hint { max-width: 48rem; }
  .actions { display: flex; flex-wrap: wrap; align-items: center; gap: 0.5rem 0.75rem; }

  @media (max-width: 860px) {
    .checklist li { grid-template-columns: minmax(0, 1fr) auto; padding: 0.875rem 1rem; }
    .checklist .detail { grid-column: 1 / -1; grid-row: 2; }
    .inbox .what { flex-direction: column; gap: 0.125rem; }
    .inbox .name, .inbox .detail { flex: none; }
    .inbox li .button { min-width: 0; }
  }
</style>
