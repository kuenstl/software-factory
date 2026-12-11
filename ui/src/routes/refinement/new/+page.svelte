<script lang="ts">
  import { page } from '$app/state';
  import { trackerName } from '#lib/tracker.ts';
  // Jira or GitHub Issues (REQ-039 AC10).
  const tracker = $derived(trackerName(page.data.me));
  import { goto } from '$app/navigation';
  import { attempt, send } from '#lib/api.ts';
  import { base } from '#lib/paths.ts';
  import type { Refinement } from '#lib/types.ts';

  let summary = $state('');
  let description = $state('');
  let problem = $state<string | null>(null);
  let busy = $state(false);

  /** Starts the refinement; the Jira issue is created only when its spec is approved (REQ-037 AC7, AC8). */
  async function start(event: SubmitEvent) {
    event.preventDefault();
    busy = true;
    let started: Refinement | undefined;
    problem = await attempt(async () => (started = await send<Refinement>('POST', '/refinements/new', { summary, description })));
    busy = false;
    if (problem === null && started) {
      await goto(`${base()}/refinement/new/${started.id}`);
    }
  }
</script>

<svelte:head><title>New feature · Software Factory</title></svelte:head>

<header class="page-head">
  <div class="page-title">
    <h1>New feature</h1>
  </div>
  <p class="lead">Refine an idea that has no {tracker} ticket yet. The agent asks before it writes; the {tracker} issue is created when you approve the spec.</p>
</header>

<form class="panel form new-feature" onsubmit={start}>
  <label for="summary">Summary</label>
  <input id="summary" bind:value={summary} maxlength="255" required autocomplete="off" />

  <label for="description">What you have in mind (optional)</label>
  <textarea id="description" rows="5" bind:value={description}></textarea>

  {#if problem}
    <p class="field-problem" role="alert">{problem}</p>
  {/if}
  <div class="actions">
    <button class="button primary" id="start" type="submit" disabled={busy || summary.trim() === ''}>Start refinement</button>
    <a class="button quiet" href="{base()}/refinement">Cancel</a>
  </div>
</form>
