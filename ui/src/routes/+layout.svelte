<script lang="ts">
  import '../styles/app.css';
  import { base } from '#lib/paths.ts';
  import { afterNavigate, invalidate, invalidateAll } from '$app/navigation';
  import { page } from '$app/state';
  import FactoryMark from '#lib/components/FactoryMark.svelte';
  import Icon from '#lib/components/Icon.svelte';
  import TitleBar from '#lib/components/TitleBar.svelte';
  import { areaKey, follow, type LiveState } from '#lib/live.ts';
  import { isCurrent, pageHref, stagePage } from '#lib/routes.ts';
  import { desktopApp, desktopWindow, offersRealMode } from '#lib/desktop.ts';
  import { browserStore } from '#lib/review-marks.ts';
  import { applyTheme, loadTheme, nextTheme, saveTheme, themeLabels, type Theme } from '#lib/theme.ts';
  import { onMount, type Snippet } from 'svelte';
  import type { LayoutData } from './$types';

  let { data, children }: { data: LayoutData; children: Snippet } = $props();

  const total = $derived(data.overview?.items.length ?? 0);
  // Inside the desktop app the demo badge offers the first-run wizard (REQ-017 AC5.6, ADR-0057).
  const app = desktopApp();
  // Inside the desktop app the window has no system title bar; the UI draws its own (REQ-017 AC10).
  const frame = desktopWindow();

  // Live updates (REQ-030): the counts and the open page read again what changed. Whenever the stream
  // opens, what changed before (while the page loaded, or while it was broken) is unknown, so
  // everything is read again.
  let live = $state<LiveState>('connecting');

  // The colour theme (REQ-020 AC9): System, Light or Dark, kept in the browser. app.html already
  // applied the saved one before the first paint; this only shows it and changes it.
  let theme = $state<Theme>('system');
  onMount(() => (theme = loadTheme(browserStore())));
  const themeIcon = $derived(theme === 'light' ? 'sun' : theme === 'dark' ? 'moon' : 'monitor');
  function chooseTheme(next: Theme) {
    theme = next;
    saveTheme(browserStore(), next);
    applyTheme(document.documentElement, next);
  }

  // On a phone the navigation is one scrolling row (DESIGN.md Layout): keep the current page's link in view.
  let nav = $state<HTMLElement>();
  $effect(() => {
    void page.url.pathname;
    const active = nav?.querySelector<HTMLElement>('a.active');
    if (nav && active && nav.scrollWidth > nav.clientWidth) {
      const [link, row] = [active.getBoundingClientRect(), nav.getBoundingClientRect()];
      nav.scrollLeft += link.left - row.left - (row.width - link.width) / 2;
    }
  });
  // In the desktop window the column scrolls, not the window (REQ-017 AC10), so the router's scroll to the
  // top of a new page has to be done here; a link to an anchor is already scrolled into view.
  let column = $state<HTMLElement>();
  afterNavigate(({ to }) => {
    if (frame && column && !to?.url.hash) column.scrollTop = 0;
  });
  onMount(() =>
    follow({
      onReady: () => void invalidateAll(),
      onChange: (area) => void invalidate(areaKey(area)),
      onState: (state) => (live = state)
    })
  );
</script>

{#if frame}
  <TitleBar controls={frame} />
{/if}
<div class="shell" class:framed={frame !== null}>
  <aside class="sidebar">
    <a class="brand" href="{base()}/"><FactoryMark /><span>Software Factory</span></a>
    <nav class="nav" aria-label="Main" bind:this={nav}>
      <a href="{base()}/" class:active={isCurrent('', page.url.pathname, base())}>
        <Icon name="inbox" /><span>Needs you</span>
        <span class="count" class:zero={total === 0} aria-label="{total} open">{total}</span>
      </a>
      <p class="nav-group" aria-hidden="true">Workflow</p>
      {#each data.overview?.stages ?? [] as stage (stage.stage)}
        {@const target = stagePage(stage.stage)}
        <a href={pageHref(target, base())} title="Stage {stage.numeral}, {stage.name}" class:active={isCurrent(target, page.url.pathname, base())}>
          <span class="stage" aria-hidden="true">{stage.numeral}</span><span>{stage.name}</span>
          <span class="count" class:zero={stage.count === 0} aria-label="{stage.count} open">{stage.count}</span>
        </a>
      {/each}
      <p class="nav-group" aria-hidden="true">Factory</p>
      <a href="{base()}/metrics" class="utility" class:active={isCurrent('metrics', page.url.pathname, base())}><Icon name="chart" /><span>Metrics</span></a>
      <a href="{base()}/health" class="utility" class:active={isCurrent('health', page.url.pathname, base())}><Icon name="health" /><span>Health &amp; settings</span></a>
      <a href="{base()}/audit" class="utility" class:active={isCurrent('audit', page.url.pathname, base())}><Icon name="audit" /><span>Audit log</span></a>
      <a href="{base()}/start" class="utility" class:active={isCurrent('start', page.url.pathname, base())}><Icon name="flag" /><span>Getting started</span></a>
    </nav>
    <div class="sidebar-foot">
      {#if data.me?.mode === 'Demo'}
        <div class="demo">
          <span class="mode">Demo mode</span>
          <span class="demo-note">Fake tracker, repo and CI</span>
          {#if offersRealMode(data.me?.mode, app)}
            <button type="button" class="switch-mode" id="switch-mode" onclick={() => app?.openSetup()}>Switch to real mode <span aria-hidden="true">→</span></button>
          {/if}
        </div>
      {/if}
      <div class="foot-line">
        {#if data.me}
          <p class="presence">
            <span class="user" title="Signed in as {data.me.user}"><span class="sr-only">Signed in as </span><strong>{data.me.user}</strong></span>
            <span class="live state" class:filled={live === 'live'} id="live" role="status">{live === 'live' ? 'Live' : live === 'connecting' ? 'Connecting…' : 'Reconnecting…'}</span>
          </p>
        {/if}
        <button type="button" class="theme-toggle" id="theme-toggle" title="Theme: {themeLabels[theme]}, switch to {themeLabels[nextTheme(theme)]}" aria-label="Theme: {themeLabels[theme]}, switch to {themeLabels[nextTheme(theme)]}" onclick={() => chooseTheme(nextTheme(theme))}><Icon name={themeIcon} /></button>
      </div>
    </div>
  </aside>
  <div class="main" bind:this={column}>
    <main class="content">
      {#if data.problem}
        <header class="page-head">
          <h1>{data.problem.status === 401 ? 'Not signed in' : 'The factory is not available'}</h1>
        </header>
        <p class="notice" id="shell-problem"><Icon name="alert" /><span>{data.problem.message}</span></p>
      {:else}
        {@render children()}
      {/if}
    </main>
  </div>
</div>
