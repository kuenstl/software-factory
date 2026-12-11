<script lang="ts">
  import { invalidateAll } from '$app/navigation';
  import { attempt, send } from '#lib/api.ts';
  import { nightName, plural, runStateClass, thousands } from '#lib/format.ts';
  import { base } from '#lib/paths.ts';
  import type { PlanRunsResponse } from '#lib/types.ts';
  import { untrack } from 'svelte';
  import { SvelteSet } from 'svelte/reactivity';
  import type { PageData } from './$types';

  let { data }: { data: PageData } = $props();
  const planner = $derived(data.planner);

  const tickets = new SvelteSet<string>();
  const versions = new SvelteSet<string>();
  let runTypeName = $state('');
  let executor = $state('');
  let busy = $state(false);
  let problems = $state<string[]>([]);

  const runType = $derived(planner.runTypes.find((t) => t.name === runTypeName));
  const count = $derived(tickets.size * versions.size);

  // The first run type and executor until the person picks others; they stay picked across reloads.
  $effect.pre(() => {
    if (!planner.runTypes.some((t) => t.name === runTypeName) && planner.runTypes.length > 0) {
      const first = planner.runTypes[0].name;
      untrack(() => pickRunType(first));
    }

    if (!planner.executors.includes(executor) && planner.executors.length > 0) {
      executor = planner.executors[0];
    }
  });

  /** A run type starts with its default prompt version. */
  function pickRunType(name: string) {
    runTypeName = name;
    versions.clear();
    const chosen = planner.runTypes.find((t) => t.name === runTypeName);
    if (chosen) {
      versions.add(chosen.defaultPromptVersion);
    }
  }

  function toggle(set: SvelteSet<string>, value: string, on: boolean) {
    if (on) {
      set.add(value);
    } else {
      set.delete(value);
    }
  }

  async function start(event: SubmitEvent) {
    event.preventDefault();
    busy = true;
    problems = [];
    let response: PlanRunsResponse | undefined;
    const request = { ticketKeys: [...tickets].sort(), runType: runTypeName, promptVersions: [...versions].sort(), executor };
    const refused = await attempt(async () => (response = await send<PlanRunsResponse>('POST', '/runs', request)));
    if (refused !== null || !response) {
      problems = refused === null ? [] : [refused];
    } else {
      problems = response.problems;
      if (response.accepted) {
        tickets.clear();
      }

      await invalidateAll();
    }

    busy = false;
  }
</script>

<svelte:head><title>Prompt lab · Software Factory</title></svelte:head>

<header class="page-head">
  <div class="page-title">
    <h1>Prompt lab</h1>
    <span class="tally" id="budget">{planner.budget.runs} of {planner.budget.maxRuns} runs tonight · {thousands(planner.budget.tokens)} tokens</span>
  </div>
  <p class="lead">For experiments. An ordinary run starts when its plan is approved. Here you pick planned tickets, a run type and two or more prompt versions; two versions of one ticket become an A/B pair on the metrics page.</p>
</header>

<section aria-labelledby="start-heading">
  <h2 id="start-heading">New experiment</h2>
  <form class="panel form" onsubmit={start}>
    <fieldset>
      <legend>Approved plans</legend>
      {#if planner.approvedPlans.length === 0}
        <p class="empty-line">No approved plan yet. <a href="{base()}/plan">Plan a ticket</a> first.</p>
      {/if}
      {#each planner.approvedPlans as ticket (ticket.key)}
        <label class="check-row">
          <input type="checkbox" checked={tickets.has(ticket.key)} onchange={(e) => toggle(tickets, ticket.key, e.currentTarget.checked)} />
          <span class="mono">{ticket.key}</span> {ticket.summary}
        </label>
      {/each}
    </fieldset>

    <label for="run-type">Run type</label>
    <select id="run-type" value={runTypeName} onchange={(e) => pickRunType(e.currentTarget.value)}>
      {#each planner.runTypes as type (type.name)}
        <option value={type.name}>{type.description}</option>
      {/each}
    </select>

    <fieldset>
      <legend>Prompt versions</legend>
      {#each runType?.promptVersions ?? [] as version (version)}
        <label class="check-row">
          <input type="checkbox" checked={versions.has(version)} onchange={(e) => toggle(versions, version, e.currentTarget.checked)} />
          <span class="mono">{version}</span>
        </label>
      {/each}
    </fieldset>

    <label for="executor">Executor</label>
    <select id="executor" bind:value={executor}>
      {#each planner.executors as name (name)}
        <option value={name}>{name}</option>
      {/each}
    </select>

    {#if problems.length > 0}
      <ul class="problems" role="alert">
        {#each problems as problem, i (i)}
          <li>{problem}</li>
        {/each}
      </ul>
    {/if}

    <div class="actions">
      <button class="button primary" type="submit" id="start" disabled={count === 0 || busy}>Start {plural(count, 'run')}</button>
    </div>
  </form>
</section>

<section aria-labelledby="started-heading">
  <div class="section-head">
    <h2 id="started-heading">Runs of the night of {nightName(planner.night)}</h2>
    <a class="button quiet" href="{base()}/implementation">Latest runs</a>
  </div>
  {#if planner.runs.length === 0}
    <p class="panel empty-line">No runs in this night yet.</p>
  {:else}
    <div class="table-wrap">
      <table class="table stack" id="runs">
        <thead><tr><th>Run</th><th>Ticket</th><th>Run type</th><th>Version</th><th>Executor</th><th>State</th></tr></thead>
        <tbody>
          {#each planner.runs as run (run.id)}
            <tr>
              <td class="key">{run.id}</td>
              <td class="key">{run.ticketKey}</td>
              <td>{run.runType}</td>
              <td class="mono">{run.promptVersion}{run.abTest ? ' (A/B)' : ''}</td>
              <td data-label="Executor">{run.executor}</td>
              <td><span class="state {runStateClass(run.status)}">{run.status}</span></td>
            </tr>
          {/each}
        </tbody>
      </table>
    </div>
  {/if}
</section>
