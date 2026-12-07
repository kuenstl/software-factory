<script lang="ts">
  import '../../../src/Factory.Web/wwwroot/app.css';
  import { base } from '#lib/paths.ts';
  import { page } from '$app/state';
  import GitterwerkMark from '#lib/components/GitterwerkMark.svelte';
  import Icon from '#lib/components/Icon.svelte';
  import { isCurrent, pageHref, stagePage } from '#lib/routes.ts';
  import type { Snippet } from 'svelte';
  import type { LayoutData } from './$types';

  let { data, children }: { data: LayoutData; children: Snippet } = $props();

  const total = $derived(data.overview?.items.length ?? 0);
</script>

<div class="shell">
  <aside class="sidebar">
    <a class="brand" href="{base()}/"><GitterwerkMark /><span>Software Factory</span></a>
    <nav class="nav" aria-label="Main">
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
      <a href="{base()}/stations" class="utility" class:active={isCurrent('stations', page.url.pathname, base())}><Icon name="timer" /><span>Station times</span></a>
      <a href="{base()}/health" class="utility" class:active={isCurrent('health', page.url.pathname, base())}><Icon name="health" /><span>Health &amp; settings</span></a>
      <a href="{base()}/audit" class="utility" class:active={isCurrent('audit', page.url.pathname, base())}><Icon name="audit" /><span>Audit log</span></a>
    </nav>
    <div class="sidebar-foot">
      {#if data.me?.mode === 'Demo'}
        <span class="mode" title="Jira, Bitbucket and TeamCity are in-memory fakes">Demo mode</span>
      {/if}
      {#if data.me}
        <span class="user">Signed in as <strong>{data.me.user}</strong></span>
      {/if}
    </div>
  </aside>
  <div class="main">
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
